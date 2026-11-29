using System.Text.Json;

namespace StalkerUI;

/// <summary>Ein Sender in der lokalen Kopie.</summary>
public sealed record CachedChannel(int Number, string Name, string Ref, string BouquetRef, string Url, string PortalId, string Cmd, string TvgId = "", string RawName = "");

/// <summary>
/// Lokale Kopie der Senderlisten (Bouquets = Playlist-Genres, mit ihren Sendern und der Zuordnung zu den Portal-Kanälen)
/// je Portal. Die App verwendet immer diese Kopie; nur beim ersten Start, nach Austausch der Playlist-Datei und über
/// „Senderlisten neu laden“ (Menü, F2 in der Kanalliste) wird sie neu aufgebaut.
/// Datei: <c>&lt;Einstellungsordner&gt;/cache/channels-&lt;host&gt;-&lt;port&gt;.json</c>
/// </summary>
public sealed class ChannelCache
{
    const int CurrentVersion = 11;

    public int Version { get; set; } = CurrentVersion;
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string PlaylistSignature { get; set; } = "";
    public DateTime SavedAt { get; set; }
    public int Matched { get; set; }
    public List<Bouquet> Bouquets { get; set; } = new();

    /// <summary>Bouquet-Name → Sender in Reihenfolge.</summary>
    public Dictionary<string, List<CachedChannel>> Services { get; set; } = new();

    static string FilePathFor(ConnectionSettings s)
    {
        var (h, port) = s.PortalHost;
        var host = new string(h.Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' ? ch : '_').ToArray());
        string mode = string.IsNullOrEmpty(Playlist.Signature()) ? "portal" : "playlist";
        return Path.Combine(AppPaths.CacheDirectory, $"channels-{host}-{port}-{mode}.json");
    }

    /// <summary>Die Kopie für dieses Portal oder <c>null</c> (keine/defekte/fremde/veraltete Kopie).</summary>
    public static ChannelCache? Load(ConnectionSettings s)
    {
        try
        {
            var path = FilePathFor(s);
            if (!File.Exists(path)) return null;
            var cache = JsonSerializer.Deserialize<ChannelCache>(File.ReadAllText(path));
            if (cache == null || cache.Version != CurrentVersion || cache.Bouquets.Count == 0) return null;
            var (host, port) = s.PortalHost;
            if (!cache.Host.Equals(host, StringComparison.OrdinalIgnoreCase) || cache.Port != port) return null;
            if (cache.PlaylistSignature != Playlist.Signature()) return null;   // Playlist wurde ausgetauscht
            return cache;
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            return null;   // defekte Datei: wie „keine Kopie“ behandeln, sie wird neu angelegt
        }
    }

    public static ChannelCache? LoadFallback(ConnectionSettings s)
    {
        try
        {
            var path = FilePathFor(s);
            if (!File.Exists(path) && Directory.Exists(AppPaths.CacheDirectory))
                path = Directory.GetFiles(AppPaths.CacheDirectory, "channels-*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() ?? "";
            if (!File.Exists(path)) return null;
            var cache = JsonSerializer.Deserialize<ChannelCache>(File.ReadAllText(path));
            return cache != null && cache.Bouquets.Count > 0 ? cache : null;
        }
        catch { return null; }
    }

    public static void Save(ConnectionSettings s, List<Bouquet> bouquets, Dictionary<string, List<Channel>> services, int matched, DateTime savedAt)
    {
        try
        {
            var (host, port) = s.PortalHost;
            var cache = new ChannelCache
            {
                Host = host,
                Port = port,
                PlaylistSignature = Playlist.Signature(),
                SavedAt = savedAt,
                Matched = matched,
                Bouquets = bouquets,
                Services = services.ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value.Select(c => new CachedChannel(c.Number, c.Name, c.Ref, c.BouquetRef, c.Url, c.PortalId, c.Cmd, c.TvgId, c.RawName)).ToList()),
            };
            var path = FilePathFor(s);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(cache));
            File.Move(tmp, path, overwrite: true);   // erst fertig schreiben, dann ersetzen
        }
        catch (Exception ex) { AppLog.Write(ex); }
    }
}
