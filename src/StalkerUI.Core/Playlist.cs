using System.Text;
using System.Text.RegularExpressions;

namespace StalkerUI;

/// <summary>Ein Eintrag der m3u-Playlist.</summary>
public sealed record PlaylistEntry(string Name, string Group, string Url, string Key, string Logo, string TvgId);

/// <summary>
/// Die m3u-Playlist liefert die Genres (group-title = Bouquets) und die Sender je Genre. Die Stream-Adresse in der
/// Playlist (z. B. http://127.0.0.1/hdmax_135924) ist nur eine Vorlage: abgespielt wird über das Portal (create_link).
/// </summary>
public static class Playlist
{
    static readonly Regex Attr = new(@"([A-Za-z0-9_-]+)=""([^""]*)""", RegexOptions.CultureInvariant);

    public static List<PlaylistEntry> Load()
    {
        var path = PortalStore.GetEffectivePlaylistPath();
        return File.Exists(path) ? Parse(File.ReadAllText(path, Encoding.UTF8)) : new List<PlaylistEntry>();
    }

    public static List<PlaylistEntry> Parse(string text)
    {
        var list = new List<PlaylistEntry>();
        string? info = null;
        foreach (var raw in text.TrimStart('\uFEFF').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase)) { info = line; continue; }
            if (line.StartsWith('#')) continue;
            if (info == null) continue;                    // URL ohne #EXTINF: ignorieren

            var attrs = Attr.Matches(info).ToDictionary(m => m.Groups[1].Value.ToLowerInvariant(), m => m.Groups[2].Value, StringComparer.OrdinalIgnoreCase);

            // Anzeigename: Text nach dem letzten Komma hinter den Attributen, sonst tvg-name
            int lastQuote = info.LastIndexOf('"');
            int comma = info.IndexOf(',', lastQuote >= 0 ? lastQuote : 0);
            var name = comma >= 0 ? info[(comma + 1)..].Trim() : "";
            if (name.Length == 0 && attrs.TryGetValue("tvg-name", out var tn)) name = tn.Trim();
            if (name.Length == 0) name = "?";

            attrs.TryGetValue("group-title", out var group);
            attrs.TryGetValue("tvg-logo", out var logo);
            attrs.TryGetValue("tvg-id", out var tvgId);
            list.Add(new PlaylistEntry(name, string.IsNullOrWhiteSpace(group) ? "–" : group.Trim(), line, KeyOf(line), logo ?? "", tvgId ?? ""));
            info = null;
        }
        return list;
    }

    /// <summary>EPG-Adressen aus der Kopfzeile („#EXTM3U x-tvg-url="…,…"“ bzw. url-tvg).</summary>
    public static List<string> EpgUrls()
    {
        var urls = new List<string>();
        try
        {
            var path = PortalStore.GetEffectivePlaylistPath();
            if (!File.Exists(path)) return urls;
            using var reader = new StreamReader(path, Encoding.UTF8);
            var head = reader.ReadLine()?.TrimStart('\uFEFF') ?? "";
            if (!head.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase)) return urls;
            foreach (Match m in Regex.Matches(head, @"(?:x-tvg-url|url-tvg)=""([^""]*)""", RegexOptions.IgnoreCase))
                urls.AddRange(m.Groups[1].Value.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries));
        }
        catch (Exception ex) { AppLog.Write(ex); }
        return urls;
    }

    /// <summary>Letzter Pfadteil der URL ohne Abfrage („http://127.0.0.1/hdmax_135924“ → „hdmax_135924“).</summary>
    public static string KeyOf(string url)
    {
        var u = url.Trim();
        int q = u.IndexOfAny(new[] { '?', '#' });
        if (q >= 0) u = u[..q];
        u = u.TrimEnd('/');
        int slash = u.LastIndexOf('/');
        var key = slash >= 0 ? u[(slash + 1)..] : u;
        return key.Length > 0 ? key : url.Trim();
    }

    /// <summary>Kurzbeschreibung für die Verbindungsmaske: „2328 Einträge in 26 Genres“.</summary>
    public static (int Entries, int Groups) Count(IReadOnlyList<PlaylistEntry> entries) =>
        (entries.Count(e => !ChannelKey.IsMarker(e.Name)), entries.Select(e => e.Group).Distinct().Count());

    /// <summary>Änderungsstempel der Playlist-Datei (macht eine gespeicherte Senderlisten-Kopie ungültig, wenn die Datei ersetzt wurde).</summary>
    public static string Signature()
    {
        try
        {
            var fi = new FileInfo(PortalStore.GetEffectivePlaylistPath());
            return fi.Exists ? $"{fi.Length}-{fi.LastWriteTimeUtc.Ticks}" : "";
        }
        catch { return ""; }
    }
}
