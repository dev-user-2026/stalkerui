namespace StalkerUI;

/// <summary>
/// Baut die Bouquets (Playlist-Genres) mit ihren Sendern auf und ordnet jeden Eintrag einem Kanal des Portals zu
/// (für create_link und das EPG). Zuordnung in dieser Reihenfolge:
/// 1. Schlüssel der Stream-Adresse (Playlist „…/hdmax_135924“ = cmd des Portals „… …/hdmax_135924“),
/// 2. dieselbe Stream-Adresse,
/// 3. Zahl am Ende des Schlüssels = Portal-ID bzw. Zahl im cmd – nur bei ähnlichem Namen,
/// 4. gleicher Name (ohne Länderpräfix, ohne Sonderzeichen).
/// Nicht zugeordnete Sender bleiben in der Liste; sie werden über ein aus der Playlist-Adresse gebildetes cmd abgespielt.
/// </summary>
public static class ChannelBuilder
{
    public static (List<Bouquet> Bouquets, Dictionary<string, List<Channel>> Services, int Matched) Build(
        IReadOnlyList<PlaylistEntry> entries, IReadOnlyList<PortalChannel> portal)
    {
        var index = new PortalIndex(portal);
        var bouquets = new List<Bouquet>();
        var services = new Dictionary<string, List<Channel>>();
        int number = 1, matched = 0;

        foreach (var e in entries)
        {
            if (ChannelKey.IsMarker(e.Name)) continue;
            if (!services.TryGetValue(e.Group, out var list))
            {
                list = new List<Channel>();
                services[e.Group] = list;
                bouquets.Add(new Bouquet(e.Group, e.Group));
            }

            var raw = ChannelKey.Display(e.Name); var ch = new Channel { Number = number++, Name = ChannelKey.CleanTitle(raw), RawName = raw, Ref = e.Key, BouquetRef = e.Group, Url = e.Url, TvgId = e.TvgId };
            if (index.Find(e) is { } p)
            {
                ch.PortalId = p.Id;
                ch.Cmd = p.Cmd;
                matched++;
            }
            list.Add(ch);
        }

        LinkEpg(services.Values.SelectMany(l => l));
        WriteBouquetLog("ChannelBuilder.Build (Playlist)", bouquets, services);
        return (bouquets, services, matched);
    }

    public static (List<Bouquet> Bouquets, Dictionary<string, List<Channel>> Services, int Matched) BuildFromPortal(
        IReadOnlyList<PortalChannel> portal, IReadOnlyDictionary<string, string> genres, bool sortBouquets = true)
    {
        var bouquets = new List<Bouquet>();
        var services = new Dictionary<string, List<Channel>>(StringComparer.OrdinalIgnoreCase);
        int number = 1;

        foreach (var p in portal)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.Name) || ChannelKey.IsMarker(p.Name)) continue;
            string group = !string.IsNullOrWhiteSpace(p.GenreId) && genres.TryGetValue(p.GenreId, out var gt) && !string.IsNullOrWhiteSpace(gt)
                ? gt
                : (!string.IsNullOrWhiteSpace(p.GenreId) ? $"Genre {p.GenreId}" : "TV");

            if (!services.TryGetValue(group, out var list))
            {
                list = new List<Channel>();
                services[group] = list;
                bouquets.Add(new Bouquet(group, group));
            }

            var raw = ChannelKey.Display(p.Name);
            var url = StalkerClient.StripCmd(p.Cmd);
            var token = url.Length > 0 ? Playlist.KeyOf(url) : p.Id;

            list.Add(new Channel
            {
                Number = p.Number > 0 ? p.Number : number++,
                Name = ChannelKey.CleanTitle(raw),
                RawName = raw,
                Ref = !string.IsNullOrWhiteSpace(token) ? token : p.Id,
                BouquetRef = group,
                Url = url,
                PortalId = p.Id,
                Cmd = p.Cmd
            });
        }

        // Mini-Genres mit weniger als 5 Sendern nur bei externer Sortierung entfernen; bei Original-Reihenfolge (Receiver) alle Bouquets behalten
        if (sortBouquets)
        {
            var filteredBouquets = bouquets.Where(b => services.TryGetValue(b.Ref, out var l) && l.Count >= 5).ToList();
            if (filteredBouquets.Count > 0)
            {
                foreach (var b in bouquets.Where(b => !filteredBouquets.Contains(b)))
                    services.Remove(b.Ref);
                bouquets = filteredBouquets;
            }
        }

        LinkEpg(services.Values.SelectMany(l => l));
        if (!sortBouquets && genres.Count > 0)
        {
            var genreOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int idx = 0;
            foreach (var kv in genres)
            {
                if (!string.IsNullOrWhiteSpace(kv.Value))
                    genreOrder.TryAdd(kv.Value, idx++);
            }
            bouquets = bouquets
                .OrderBy(b => genreOrder.TryGetValue(b.Name, out var pos) ? pos : int.MaxValue)
                .ToList();
        }
        var finalBouquets = sortBouquets ? SortBouquets(bouquets) : bouquets;
        try
        {
            var helperDir = @"C:\MyProjects\Development\_dev_user_2026\Stalker\stalkerui-helper";
            var logDir = Directory.Exists(helperDir) ? helperDir : AppPaths.DataDirectory;
            var lines = new List<string>
            {
                $"=== Bouquets Log ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) | sortBouquets={sortBouquets} | genres.Count={genres.Count} | portalChannels={portal.Count} ===",
                "--- 1. get_genres (Reihenfolge vom Server/Receiver) ---"
            };
            int gi = 1;
            foreach (var kv in genres)
                lines.Add($"  {gi++:D2}. id='{kv.Key}' -> title='{kv.Value}'");
            lines.Add("--- 2. Erzeugte Bouquets (nach Filter & Sortierung) ---");
            int bi = 1;
            foreach (var b in finalBouquets)
            {
                int cnt = services.TryGetValue(b.Ref, out var sl) ? sl.Count : 0;
                lines.Add($"  {bi++:D2}. Ref='{b.Ref}' | Name='{b.Name}' | Sender={cnt}");
            }
            File.WriteAllText(Path.Combine(logDir, "bouquets.log"), string.Join(Environment.NewLine, lines) + Environment.NewLine, new System.Text.UTF8Encoding(false));
        }
        catch { }
        return (finalBouquets, services, portal.Count);
    }
    public static void WriteBouquetLog(string source, IReadOnlyList<Bouquet> bouquets, IReadOnlyDictionary<string, List<Channel>> services, IReadOnlyDictionary<string, string>? rawGenres = null)
    {
        try
        {
            var helperDir = @"C:\MyProjects\Development\_dev_user_2026\Stalker\stalkerui-helper";
            var logDir = Directory.Exists(helperDir) ? helperDir : AppPaths.DataDirectory;
            var lines = new List<string>
            {
                $"=== Bouquets Log ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) | Quelle: {source} | Bouquets={bouquets.Count} ==="
            };
            if (rawGenres != null && rawGenres.Count > 0)
            {
                lines.Add("--- Roh-Genres vom Portal (get_genres) ---");
                int gi = 1;
                foreach (var kv in rawGenres)
                    lines.Add($"  {gi++:D2}. id='{kv.Key}' -> title='{kv.Value}'");
            }
            lines.Add("--- Geladene Bouquets in App-Reihenfolge ---");
            int bi = 1;
            foreach (var b in bouquets)
            {
                int cnt = services.TryGetValue(b.Ref, out var sl) ? sl.Count : 0;
                lines.Add($"  {bi++:D2}. Ref='{b.Ref}' | Name='{b.Name}' | Sender={cnt}");
            }
            File.WriteAllText(Path.Combine(logDir, "bouquets.log"), string.Join(Environment.NewLine, lines) + Environment.NewLine, new System.Text.UTF8Encoding(false));
        }
        catch { }
    }
    static int BouquetPriority(string title)
    {
        var t = (title ?? "").Trim();
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"(?i)(^|[^a-zäöüß])(de|ger|germany|deutsch|deutschland)([^a-zäöüß]|$)")) return 0;
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"(?i)(^|[^a-zäöüß])(at|aut|austria|österreich|oesterreich)([^a-zäöüß]|$)")) return 1;
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"(?i)(^|[^a-zäöüß])(ch|sui|switzerland|schweiz)([^a-zäöüß]|$)")) return 2;
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"(?i)(adult|xxx|18\+|erotik|porn|for adults)")) return 3;
        return 4;
    }

    static List<Bouquet> SortBouquets(List<Bouquet> bouquets) =>
        bouquets
            .OrderBy(b => BouquetPriority(b.Name))
            .ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    /// <summary>Einträge mit gleicher Portal-ID (derselbe Sender in mehreren Bouquets) teilen sich ihre EPG-Daten.</summary>
    public static void LinkEpg(IEnumerable<Channel> channels)
    {
        var shared = new Dictionary<string, EpgData>();
        foreach (var c in channels)
        {
            if (c.PortalId.Length == 0) continue;
            if (!shared.TryGetValue(c.PortalId, out var data)) shared[c.PortalId] = data = new EpgData();
            c.Epg = data;
        }
    }

    public sealed class PortalIndex
    {
        readonly Dictionary<string, PortalChannel> _byToken = new(), _byUrl = new(), _byId = new(), _byDigits = new(), _byName = new(), _byEpgName = new();

        public PortalIndex(IReadOnlyList<PortalChannel> portal)
        {
            foreach (var p in portal)
            {
                var url = StalkerClient.StripCmd(p.Cmd);
                if (url.Length > 0)
                {
                    var token = Playlist.KeyOf(url);
                    _byToken.TryAdd(ChannelKey.Of(token), p);
                    _byUrl.TryAdd(NormUrl(url), p);
                    var digits = TrailingDigits(token);
                    if (digits.Length > 0) _byDigits.TryAdd(digits, p);
                }
                if (p.Id.Length > 0) _byId.TryAdd(p.Id, p);
                var name = ChannelKey.Name(p.Name);
                if (name.Length > 0) _byName.TryAdd(name, p);
                var epgName = ChannelKey.EpgName(p.Name);
                if (epgName.Length > 0) _byEpgName.TryAdd(epgName, p);
            }
        }

        public PortalChannel? Find(PlaylistEntry e)
        {
            if (_byToken.TryGetValue(ChannelKey.Of(e.Key), out var p)) return p;
            if (_byUrl.TryGetValue(NormUrl(e.Url), out p)) return p;

            var name = ChannelKey.Name(e.Name);
            var digits = TrailingDigits(e.Key);
            if (digits.Length > 0)
            {
                if (_byDigits.TryGetValue(digits, out p) && Similar(name, ChannelKey.Name(p.Name))) return p;
                if (_byId.TryGetValue(digits, out p) && Similar(name, ChannelKey.Name(p.Name))) return p;
            }
            if (e.Group.Contains("24 - 7", StringComparison.OrdinalIgnoreCase) || e.Group.Contains("24/7", StringComparison.OrdinalIgnoreCase)) return null;
            if (name.Length > 0 && _byName.TryGetValue(name, out p)) return p;
            var epgName = ChannelKey.EpgName(e.Name);
            return epgName.Length > 0 && _byEpgName.TryGetValue(epgName, out p) ? p : null;
        }

        static string NormUrl(string url) => url.Trim().TrimEnd('/').ToLowerInvariant();

        static string TrailingDigits(string s)
        {
            int i = s.Length;
            while (i > 0 && char.IsDigit(s[i - 1])) i--;
            return s[i..];
        }

        static bool Similar(string a, string b) =>
            a.Length > 0 && b.Length > 0 && a.Contains("sky", StringComparison.Ordinal) == b.Contains("sky", StringComparison.Ordinal) && (a == b || (a.Length >= 4 && b.Length >= 4 && (a.Contains(b) || b.Contains(a))));
    }
}
