using System.Text.RegularExpressions;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    const string SatPrefix = "sat:";
    bool _satMode;
    List<Bouquet> _stalkerBouquets = new();
    List<Bouquet> _satBouquets = new();

    public bool SatMode => _satMode;
    public event Action? SatImportDialogRequested;
    public string LastMissingSatReportPath { get; private set; } = "";
    public int LastMissingSatCount { get; private set; }

    static readonly (string From, string To)[] SatNameAliases =
    {
        ("skyscifi", "syfy"), ("skyscifi", "syfy"), ("skyscifi", "syfy"), ("historychannel", "history"), ("thehistorychannel", "history"), ("deluxedancebykontor", "deluxedance"), ("jukebox", "jukeboxtv"), ("radiobremen", "radiobrementv"), ("puls4austria", "puls4"), ("servustvoesterreich", "servustv"), ("servustvdeutschland", "servustv"), ("srfzweihd", "srf2"), ("srfzwei", "srf2"), ("sf2", "srf2"), ("srfeinshd", "srf1"), ("srfeins", "srf1"), ("sf1", "srf1"), ("eurosport2international", "eurosport2"), ("hustlertvcz", "hustler"), ("hustlercz", "hustler"), ("hustlertv", "hustler"), ("sifi", "syfy"), ("scifi", "syfy"), ("rtlplus", "rtlup"),
        ("skycinemaharrypotter", "skycinemafeelgood"), ("skyharrypotter", "skycinemafeelgood"),
        ("skycinemafeelgood", "skycinemafamily"), ("skycinemablockbuster", "skycinemahighlights"), ("skycinemahits", "skycinemahighlights"),
        ("skycinemabestof", "skycinemahighlights"), ("skycinemaspecial", "skycinemahighlights"),
        ("skycinemathriller", "skycinemaaction"), ("skycinemapremieren24", "skycinemapremieren"),
        ("tntserie", "warnertvserie"), ("tntfilm", "warnertvfilm"), ("tntcomedy", "warnertvcomedy"),
        ("fox", "skyshowcase"), ("foxchannel", "skyshowcase"),
        ("spiegelgeschichte", "skyhistory"), ("spiegelwissen", "curiositychannel"),
        ("skysporthd1", "skysporttopevent"), ("skysporthd2", "skysportmix"),
        ("brfernsehensued", "brsued"), ("brfernsehennord", "brnord"), ("brfernsehen", "br"),
        ("ndrfsnds", "ndr"), ("ndrfshh", "ndr"), ("ndrfsmv", "ndr"), ("ndrfssh", "ndr"),
        ("mdrsachsenanhalt", "mdr"), ("mdrsachsen", "mdr"), ("mdrthueringen", "mdr"),
        ("swrfernsehenbw", "swr"), ("swrfernsehenrp", "swr"),
        ("rbbberlin", "rbb"), ("rbbbrandenburg", "rbb"), ("srfernsehen", "sr"), ("hrfernsehen", "hr"),
        ("arddaserste", "daserste"), ("sateins", "sat1"), ("prosieben", "pro7"),
        ("rtlzwei", "rtl2"), ("kabeleins", "kabel1"), ("dreisat", "3sat"),
        ("natgeowild", "nationalgeographicwild"), ("natgeo", "nationalgeographic"),
        ("n24doku", "weltdoku"), ("n24", "welt"), ("eurosport1", "eurosport"),
        ("nickcc", "nickelodeon"), ("nickcomedycentral", "comedycentral"),
        ("waltdisneychannel", "disneychannel"), ("disneytv", "disneychannel"),
        ("serien", "serienplus"), ("s", "serienplus"), ("splus", "serienplus"),
        ("anixeserie", "anixeplus"), ("anixehdserie", "anixeplus"),
        ("dfbtvfree", "dfbtv"), ("leotv2206", "leotv"),
        ("penthousegoldcz", "penthousegold"), ("penthouserealitytvcz", "penthousereality"), ("penthouserealitytv", "penthousereality"),
        ("srfzweihd", "srf2"), ("srfeinshd", "srf1"),
        ("uhd1byastrahd", "uhd1"), ("uhd1byastra", "uhd1"),
        ("dorcelxxx", "dorceltv"), ("vividred", "vividtv"),
    };

    static string NormalizeSatKey(string rawName)
    {
        var noPipes = Regex.Replace(rawName ?? "", @"^(?:XXX\s*:\s*)?(?:\[[^\]]+\]\s*)*|\|[^|]+\||\([^)]*\)|\b(?:CZ|SK|FREE|SD|HD|FHD|UHD|4K)\b", " ", RegexOptions.IgnoreCase);
        var k = ChannelKey.CleanKey(noPipes);
        foreach (var (from, to) in SatNameAliases)
        {
            if (k == from) return to;
            if (k.StartsWith(from, StringComparison.Ordinal) && k.Length <= from.Length + 4)
                k = to + k.Substring(from.Length);
        }
        return k;
    }

    static string StripRegionSuffix(string key)
    {
        string[] suffixes = { "fernsehen", "sued", "nord", "ost", "west", "koeln", "koln", "duesseldorf", "dusseldorf", "dortmund", "essen", "bielefeld", "muenster", "munster", "siegen", "aachen", "wuppertal", "bonn", "duisburg", "nds", "bw", "rp", "sachsen", "berlin", "brandenburg", "austria", "schweiz", "deutschland", "oesterreich" };
        var res = key;
        foreach (var s in suffixes)
            if (res.Length > s.Length + 2 && res.EndsWith(s, StringComparison.Ordinal))
                res = res.Substring(0, res.Length - s.Length);
        return res;
    }

    static List<Channel>? FindStalkerMatches(string rawSatName, Dictionary<string, List<Channel>> byKey, Dictionary<string, List<Channel>> byRegionKey)
    {
        var key = NormalizeSatKey(rawSatName);
        if (key.Length == 0) return null;
        if (key.Contains("hustler", StringComparison.Ordinal))
        {
            var isBlue = key.Contains("blue", StringComparison.Ordinal);
            var hMatches = byKey
                .Where(kv => kv.Key.Contains("hustler", StringComparison.Ordinal) && kv.Key.Contains("blue", StringComparison.Ordinal) == isBlue)
                .SelectMany(kv => kv.Value)
                .Distinct()
                .ToList();
            if (hMatches.Count > 0) return hMatches;
        }
        if (byKey.TryGetValue(key, out var exact)) return exact;
        var noFs = key.Replace("fernsehen", "");
        if (noFs.Length >= 3 && byKey.TryGetValue(noFs, out var m2)) return m2;
        var regKey = StripRegionSuffix(noFs);
        if (regKey.Length >= 2 && byRegionKey.TryGetValue(regKey, out var m3)) return m3;
        return null;
    }
    (Dictionary<string, List<Channel>> ByKey, Dictionary<string, List<Channel>> ByRegionKey) BuildStalkerLookup(List<Channel> snapshot)
    {
        var byKey = new Dictionary<string, List<Channel>>();
        var byRegionKey = new Dictionary<string, List<Channel>>();
        foreach (var c in snapshot.Where(x => !ChannelKey.IsMarker(x.Name)))
        {
            var raw = string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName;
            var k = NormalizeSatKey(raw);
            if (k.Length == 0) continue;
            if (!byKey.TryGetValue(k, out var list)) byKey[k] = list = new List<Channel>();
            list.Add(c);
            var noFs = k.Replace("fernsehen", "");
            if (noFs != k) { if (!byKey.TryGetValue(noFs, out var list2)) byKey[noFs] = list2 = new List<Channel>(); list2.Add(c); }
            var rk = StripRegionSuffix(noFs);
            if (rk.Length >= 2) { if (!byRegionKey.TryGetValue(rk, out var rlist)) byRegionKey[rk] = rlist = new List<Channel>(); rlist.Add(c); }
        }
        return (byKey, byRegionKey);
    }

    (Dictionary<string, List<Channel>> Services, List<Bouquet> Bouquets) ComputeSatBouquets(List<ImportedSatBouquet> imported, List<Channel> snapshot, Action<string>? progress = null)
    {
        var services = new Dictionary<string, List<Channel>>();
        var bouquets = new List<Bouquet>();
        if (imported.Count == 0) return (services, bouquets);
        progress?.Invoke($"Indexiere {snapshot.Count} Kanäle …");
        var (byKey, byRegionKey) = BuildStalkerLookup(snapshot);
        int num = 1;
        bool favChanged = false;
        for (int i = 0; i < imported.Count; i++)
        {
            var sb = imported[i];
            progress?.Invoke($"Bouquet {i + 1}/{imported.Count}: {sb.Name} …");
            bool isFavBouquet = OpenAtvImporter.IsFavoritesBouquetName(sb.Name);
            var bRef = SatPrefix + sb.Name;
            var list = new List<Channel>();
            var seenInBouquet = new HashSet<string>();
            foreach (var rawSatName in sb.ChannelNames)
            {
                var matches = FindStalkerMatches(rawSatName, byKey, byRegionKey);
                if (matches == null || matches.Count == 0) continue;
                var ordered = OrderVariants(matches);
                var src = ordered.First();
                var dedupKey = rawSatName.Trim().ToLowerInvariant();
                if (!seenInBouquet.Add(dedupKey)) continue;
                var ch = new Channel { Number = num++, Name = rawSatName.Trim(), RawName = src.RawName, Ref = src.Ref + "|" + rawSatName.Trim().ToLowerInvariant(), BouquetRef = bRef, Url = src.Url, PortalId = src.PortalId, Cmd = src.Cmd, TvgId = src.TvgId, Variants = ordered };
                if (isFavBouquet)
                {
                    var fk = FavKey(ch);
                    if (!_settings.Favorites.Contains(fk))
                    {
                        _settings.Favorites.Add(fk);
                        favChanged = true;
                    }
                }
                else
                {
                    list.Add(ch);
                }
            }
            if (!isFavBouquet && list.Count > 0) { services[bRef] = list; bouquets.Add(new Bouquet(bRef, sb.Name)); }
        }
        if (favChanged) _settings.Save();
        return (services, bouquets);
    }

    void BuildSatBouquetsFrom(List<ImportedSatBouquet> imported)
    {
        var snapshot = _services.Where(kv => !kv.Key.StartsWith(SatPrefix) && kv.Key != FavRef).SelectMany(kv => kv.Value).GroupBy(c => c.Ref).Select(g => g.First()).ToList();
        var (services, bouquets) = ComputeSatBouquets(imported, snapshot);
        foreach (var k in _services.Keys.Where(k => k.StartsWith(SatPrefix)).ToList()) _services.Remove(k);
        foreach (var kv in services) _services[kv.Key] = kv.Value;
        _satBouquets = bouquets;
    }

    void ApplyBouquetWorld(bool useSat, bool preserveCurrentBouquet = false)
    {
        var currentRef = (preserveCurrentBouquet && _bouquets.Count > 0 && _bouquet >= 0 && _bouquet < _bouquets.Count) ? _bouquets[_bouquet].Ref : null;
        _satMode = useSat && _satBouquets.Count > 0;
        _bouquets = new List<Bouquet>(_satMode ? _satBouquets : _stalkerBouquets);
        SyncFavoritesBouquet();
        if (currentRef != null) { int idx = _bouquets.FindIndex(b => b.Ref == currentRef); _bouquet = idx >= 0 ? idx : 0; }
        else if (!string.IsNullOrEmpty(_settings.LastBouquet)) { int idx = _bouquets.FindIndex(b => b.Ref == _settings.LastBouquet); _bouquet = idx >= 0 ? idx : 0; }
        else _bouquet = 0; if (_satMode && _bouquet >= 0 && _bouquet < _bouquets.Count && _bouquets[_bouquet].Ref == AllRef) { int firstSat = _bouquets.FindIndex(b => b.Ref.StartsWith(SatPrefix)); if (firstSat >= 0) _bouquet = firstSat; }
        Raise(nameof(BouquetName));
        Raise(nameof(SatMode));
    }

    void WriteMissingSatReport(List<ImportedSatBouquet> imported, List<Channel> snapshot)
    {
        var (byKey, byRegionKey) = BuildStalkerLookup(snapshot);
        var lines = new List<string>();
        int missingCount = 0;
        foreach (var sb in imported)
        {
            var missing = new List<string>();
            foreach (var raw in sb.ChannelNames.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (FindStalkerMatches(raw, byKey, byRegionKey) != null) continue;
                missingCount++;
                var k = NormalizeSatKey(raw);
                var hint = byKey.Keys.Where(c => k.Length >= 5 && c.Length >= 5 && (c.StartsWith(k, StringComparison.Ordinal) || k.StartsWith(c, StringComparison.Ordinal))).Select(c => byKey[c].First().CleanName).FirstOrDefault();
                missing.Add(hint != null ? $"  - {raw}   (ähnlich in Stalker: {hint})" : $"  - {raw}");
            }
            if (missing.Count > 0) { lines.Add($"=== {sb.Name} ({missing.Count} nicht gefunden) ==="); lines.AddRange(missing); lines.Add(""); }
        }
        LastMissingSatCount = missingCount;
        var appReport = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StalkerUI", "sat_nicht_gefunden.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(appReport)!);
        File.WriteAllText(appReport, $"Fehlende Sat-Programme: {missingCount}\r\n\r\n" + string.Join("\r\n", lines), new System.Text.UTF8Encoding(false));
        LastMissingSatReportPath = appReport;
    }

    public async Task<string> ImportOpenAtvBouquetsAsync(string ip, string user, string pass, Action<string>? onProgress = null)
    {
        _settings.SatIp = ip.Trim(); _settings.SatUser = user.Trim(); _settings.SatPass = pass; _settings.Save();
        onProgress?.Invoke("1/4 Lade Bouquets vom Receiver …");
        var imported = await OpenAtvImporter.FetchFromReceiverAsync(_settings.SatIp, _settings.SatUser, _settings.SatPass);
        if (imported.Count == 0)
            throw new InvalidOperationException("Keine Bouquets vom Receiver empfangen (IP/Passwort/OpenWebif prüfen).");
        var snapshot = _services.Where(kv => !kv.Key.StartsWith(SatPrefix) && kv.Key != FavRef).SelectMany(kv => kv.Value).GroupBy(c => c.Ref).Select(g => g.First()).ToList();
        if (_api != null)
        {
            try
            {
                var gMap = await _api.GetGenresAsync(); var allPortal = await _api.GetChannelsForGenresAsync(gMap);
                if (allPortal.Count > 0)
                {
                    snapshot = allPortal.Select(p =>
                    {
                        var raw = ChannelKey.Display(p.Name);
                        var url = StalkerClient.StripCmd(p.Cmd);
                        var token = url.Length > 0 ? Playlist.KeyOf(url) : p.Id;
                        return new Channel { Number = p.Number, Name = ChannelKey.CleanTitle(raw), RawName = raw, Ref = !string.IsNullOrWhiteSpace(token) ? token : p.Id, Url = url, PortalId = p.Id, Cmd = p.Cmd };
                    }).ToList();
                }
            }
            catch { }
        }
        var (services, bouquets) = await Task.Run(() => ComputeSatBouquets(imported, snapshot, msg => onProgress?.Invoke("2/4 " + msg)));
        onProgress?.Invoke("3/4 Erstelle Bericht …");
        await Task.Run(() => WriteMissingSatReport(imported, snapshot));
        onProgress?.Invoke("4/4 Übernehme Bouquets …");
        foreach (var k in _services.Keys.Where(k => k.StartsWith(SatPrefix)).ToList()) _services.Remove(k);
        foreach (var kv in services) _services[kv.Key] = kv.Value;
        _satBouquets = bouquets;
        int totalSat = imported.Sum(b => b.ChannelNames.Count);
        int matched = _satBouquets.Sum(b => _services.TryGetValue(b.Ref, out var l) ? l.Count : 0);
        if (PortalStore.HasGlobalPlaylist())
        {
            PortalStore.SetPortalListMode(_settings, 2);
            _satMode = false;
            await ReloadChannelListsAsync(forceRebuild: true);
        }
        else if (_satBouquets.Count > 0)
        {
            ApplyBouquetWorld(useSat: true);
            if (Mode == UiMode.ChannelList) await ReloadListAsync(Current, 0, refreshEpg: false);
        }
        var summary = $"Fertig: {imported.Count} Bouquets ({matched}/{totalSat} zugeordnet, {LastMissingSatCount} fehlen)";
        onProgress?.Invoke(summary); Notify(summary); return summary;
    }
}
