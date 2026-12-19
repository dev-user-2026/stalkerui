using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace StalkerUI;

/// <summary>Eine öffentliche XMLTV-Quelle. <see cref="Fallback"/>: nur abrufen, wenn nach allen anderen Quellen noch Sender ohne Programm sind (große Sammeldateien).</summary>
public sealed record XmltvSource(string Url, bool Fallback = false);

/// <summary>Sender, für die EPG gesucht wird: Schlüssel (<see cref="Channel.EpgKey"/>), tvg-id der Playlist und vergleichbarer Name.</summary>
public sealed record EpgTarget(string Key, string TvgId, string NameKey);

/// <summary>Ergebnis eines Laufs: Programm je Sender-Schlüssel.</summary>
public sealed class XmltvStore
{
    public const int CurrentVersion = 3;
    public int Version { get; set; } = CurrentVersion;
    public DateTime SavedAt { get; set; }
    public int SourcesUsed { get; set; }
    public Dictionary<string, List<EpgEvent>> Events { get; set; } = new();

    static string FilePath => Path.Combine(AppPaths.CacheDirectory, "epg-xmltv.json");

    public static XmltvStore? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var s = JsonSerializer.Deserialize<XmltvStore>(File.ReadAllText(FilePath));
            return s != null && s.Version == CurrentVersion ? s : null;
        }
        catch (Exception ex) { AppLog.Write(ex); return null; }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.CacheDirectory);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex) { AppLog.Write(ex); }
    }
}

/// <summary>
/// Lädt öffentliche XMLTV-Dateien (auch .gz), ordnet deren Kanäle den Playlist-Sendern zu (tvg-id, sonst Name ohne Länderpräfix und
/// Qualitätszusatz) und behält nur das Programm der nächsten Tage. Quellen werden der Reihe nach abgearbeitet; spätere Quellen füllen nur
/// Sender, die noch kein Programm haben. Läuft komplett im Hintergrund (Download und Auswertung gestreamt, wenig Speicher).
/// </summary>
public static class XmltvUpdater
{
    const int MaxEventsPerChannel = 600;
    const long MaxDownloadBytes = 500L * 1024 * 1024;
    static readonly TimeSpan Past = TimeSpan.FromHours(1), Future = TimeSpan.FromDays(4);

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "StalkerUI/" + AppInfo.Version);
        return c;
    }

    /// <summary>Alle Quellen abarbeiten. <paramref name="progress"/> erhält (Nr., Anzahl, URL).</summary>
    public static async Task<XmltvStore> UpdateAsync(IReadOnlyList<XmltvSource> sources, IReadOnlyList<EpgTarget> targets,
        Action<int, int, string>? progress = null, CancellationToken ct = default)
    {
        var store = new XmltvStore();
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);       // tvg-id → Schlüssel
        var names = new Dictionary<string, HashSet<string>>();                              // Name → Schlüssel
        foreach (var t in targets)
        {
            if (t.TvgId.Length > 0) ids.TryAdd(t.TvgId, t.Key);
            if (t.NameKey.Length >= 3)
            {
                if (!names.TryGetValue(t.NameKey, out var set)) names[t.NameKey] = set = new HashSet<string>();
                set.Add(t.Key);
            }
        }
        var allKeys = targets.Select(t => t.Key).Distinct().ToList();

        // Normale Quellen: Downloads laufen parallel (höchstens 3), ausgewertet wird der Reihe nach (Priorität). Fallback-Quellen nur bei Bedarf.
        var normal = sources.Where(s => !s.Fallback).ToList();
        var fallback = sources.Where(s => s.Fallback).ToList();
        var gate = new SemaphoreSlim(3);   // bewusst ohne Dispose: Downloads können nach einem Abbruch noch auslaufen
        var downloads = normal.Select(s => Task.Run(async () =>
        {
            await gate.WaitAsync(ct);
            try { return await DownloadSafeAsync(s.Url, ct); }
            finally { gate.Release(); }
        }, ct)).ToList();

        int n = 0, total = sources.Count;
        try
        {
            for (int i = 0; i < normal.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Invoke(++n, total, normal[i].Url);
                var file = await downloads[i];
                await ParseSourceAsync(normal[i].Url, file, ids, names, store, ct);
            }

            foreach (var source in fallback)
            {
                ct.ThrowIfCancellationRequested();
                n++;
                if (allKeys.All(store.Events.ContainsKey)) break;                          // alles abgedeckt: Sammeldatei nicht nötig
                progress?.Invoke(n, total, source.Url);
                var file = await DownloadSafeAsync(source.Url, ct);
                await ParseSourceAsync(source.Url, file, ids, names, store, ct);
            }
        }
        finally
        {
            // übrige temporäre Dateien (Abbruch) aufräumen
            foreach (var d in downloads)
                if (d.IsCompletedSuccessfully) TryDelete(d.Result);
        }

        store.SavedAt = DateTime.Now;
        return store;
    }

    static async Task<string?> DownloadSafeAsync(string url, CancellationToken ct)
    {
        try { return await DownloadAsync(url, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { AppLog.Write($"EPG-Quelle {url}: {ex.Message}"); return null; }
    }

    static async Task ParseSourceAsync(string url, string? file, Dictionary<string, string> ids, Dictionary<string, HashSet<string>> names,
        XmltvStore store, CancellationToken ct)
    {
        if (file == null) return;
        try
        {
            var got = await Task.Run(() => Parse(file, ids, names, store.Events, ct), ct);
            foreach (var (key, events) in got) store.Events[key] = events;
            if (got.Count > 0) store.SourcesUsed++;
            AppLog.Write($"EPG-Quelle {url}: {got.Count} Sender zugeordnet");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { AppLog.Write($"EPG-Quelle {url}: {ex.Message}"); }
        finally { TryDelete(file); }
    }

    // ───────────── Download ─────────────

    /// <summary>Lädt die Quelle in eine temporäre Datei (<c>null</c> bei 404 und ähnlichen Fehlern, damit die nächste Quelle drankommt).</summary>
    static async Task<string?> DownloadAsync(string url, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
        {
            AppLog.Write($"EPG-Quelle {url}: HTTP {(int)resp.StatusCode}");
            return null;
        }
        if (resp.Content.Headers.ContentLength is > MaxDownloadBytes)
        {
            AppLog.Write($"EPG-Quelle {url}: zu groß ({resp.Content.Headers.ContentLength} Bytes), übersprungen");
            return null;
        }

        Directory.CreateDirectory(AppPaths.CacheDirectory);
        var path = Path.Combine(AppPaths.CacheDirectory, "epg-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using var input = await resp.Content.ReadAsStreamAsync(ct);
            await using var output = File.Create(path);
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                total += read;
                if (total > MaxDownloadBytes) throw new InvalidOperationException("Download zu groß");
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
            }
            return path;
        }
        catch { TryDelete(path); throw; }
    }

    static void TryDelete(string? path)
    {
        try { if (path != null && File.Exists(path)) File.Delete(path); } catch { /* Aufräumen ist optional */ }
    }

    // ───────────── Auswertung ─────────────

    /// <summary>Liest eine XMLTV-Datei; liefert je Sender-Schlüssel (nur solche ohne bisheriges Programm) die Sendungen.</summary>
    static Dictionary<string, List<EpgEvent>> Parse(string file, Dictionary<string, string> ids, Dictionary<string, HashSet<string>> names,
        Dictionary<string, List<EpgEvent>> already, CancellationToken ct)
    {
        using var raw = File.OpenRead(file);
        Stream stream = raw;
        var magic = new byte[2];
        int got = raw.Read(magic, 0, 2);
        raw.Position = 0;
        if (got == 2 && magic[0] == 0x1F && magic[1] == 0x8B) stream = new GZipStream(raw, CompressionMode.Decompress);

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreWhitespace = true, IgnoreComments = true, CheckCharacters = false };
        using var reader = XmlReader.Create(stream, settings);

        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);   // XMLTV-Kanal-ID → unsere Schlüssel
        var collected = new Dictionary<(string Key, string XmlId), List<EpgEvent>>();
        var now = DateTime.Now;
        DateTime from = now - Past, to = now + Future;

        reader.MoveToContent();
        while (!reader.EOF)
        {
            ct.ThrowIfCancellationRequested();
            if (reader.NodeType == XmlNodeType.Element && reader.Name == "channel")
            {
                var el = (XElement)XNode.ReadFrom(reader);
                var id = (string?)el.Attribute("id") ?? "";
                var keys = new List<string>();
                if (ids.TryGetValue(id, out var byId)) keys.Add(byId);
                var strippedId = System.Text.RegularExpressions.Regex.Replace(id, @"\.(?:de|at|ch|tv|com|net|org|uk|eu|info|hd|sd|fhd|uhd)$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                var idName = ChannelKey.EpgName(strippedId);
                var firstDn = el.Elements("display-name").Select(dn => ChannelKey.EpgName(dn.Value)).FirstOrDefault(nk => nk.Length >= 3);
                bool isSkyXml = idName.Contains("sky", StringComparison.OrdinalIgnoreCase) || (firstDn != null && firstDn.Contains("sky", StringComparison.OrdinalIgnoreCase));
                if (firstDn != null && names.TryGetValue(firstDn, out var set))
                    keys.AddRange(isSkyXml ? set.Where(k => k.Contains("sky", StringComparison.OrdinalIgnoreCase)) : set.Where(k => !k.Contains("sky", StringComparison.OrdinalIgnoreCase)));
                if (keys.Count == 0 && idName.Length >= 3 && names.TryGetValue(idName, out var byIdName))
                    keys.AddRange(isSkyXml ? byIdName.Where(k => k.Contains("sky", StringComparison.OrdinalIgnoreCase)) : byIdName.Where(k => !k.Contains("sky", StringComparison.OrdinalIgnoreCase)));
                keys = keys.Distinct().Where(k => !already.ContainsKey(k)).ToList();
                if (id.Length > 0 && keys.Count > 0) map[id] = keys;
                continue;
            }

            if (reader.NodeType == XmlNodeType.Element && reader.Name == "programme")
            {
                var chId = reader.GetAttribute("channel") ?? "";
                if (!map.TryGetValue(chId, out var keys)) { reader.Skip(); continue; }

                var el = (XElement)XNode.ReadFrom(reader);
                if (!TryParseTime((string?)el.Attribute("start"), out var start) || !TryParseTime((string?)el.Attribute("stop"), out var stop) || stop <= start) continue;
                if (stop < from || start > to) continue;

                var title = el.Elements("title").Select(t => t.Value.Trim()).FirstOrDefault(t => t.Length > 0);
                if (title == null || IsDummyTitle(title)) continue;
                var sub = el.Elements("sub-title").Select(t => t.Value.Trim()).FirstOrDefault(t => t.Length > 0);
                var desc = el.Elements("desc").Select(t => t.Value.Trim()).FirstOrDefault(t => t.Length > 0) ?? "";
                if (sub != null) desc = desc.Length > 0 ? sub + "\r\n" + desc : sub;
                var ev = new EpgEvent(start, stop - start, title, desc.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n"));

                foreach (var key in keys)
                {
                    if (!collected.TryGetValue((key, chId), out var list)) collected[(key, chId)] = list = new List<EpgEvent>();
                    if (list.Count < MaxEventsPerChannel) list.Add(ev);
                }
                continue;
            }
            reader.Read();
        }

        // je Sender die XMLTV-Kanal-ID mit den meisten Sendungen
        var result = new Dictionary<string, List<EpgEvent>>();
        foreach (var g in collected.GroupBy(kv => kv.Key.Key))
        {
            var best = g.OrderByDescending(kv => kv.Value.Count).First().Value;
            result[g.Key] = best.OrderBy(e => e.Start).ToList();
        }
        return result;
    }

    static bool IsDummyTitle(string title) =>
        title.StartsWith("Xplore(lang=", StringComparison.OrdinalIgnoreCase) ||
        title.Equals("No information", StringComparison.OrdinalIgnoreCase) ||
        title.Equals("No data", StringComparison.OrdinalIgnoreCase) ||
        title.Equals("Keine Information", StringComparison.OrdinalIgnoreCase) ||
        title.Equals("Kein EPG", StringComparison.OrdinalIgnoreCase);

    /// <summary>XMLTV-Zeit („20261121203000 +0100“) → lokale Zeit; ohne Zeitzonenangabe gilt UTC.</summary>
    static bool TryParseTime(string? s, out DateTime local)
    {
        local = default;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var parts = s.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var digits = parts[0];
        if (digits.Length < 12) return false;
        digits = digits.PadRight(14, '0')[..14];
        if (!DateTime.TryParseExact(digits, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return false;

        var offset = TimeSpan.Zero;
        if (parts.Length > 1)
        {
            var o = parts[1].Trim();
            if (o.Length >= 5 && (o[0] == '+' || o[0] == '-')
                && int.TryParse(o.AsSpan(1, 2), out var hh) && int.TryParse(o.AsSpan(3, 2), out var mm))
                offset = new TimeSpan(hh, mm, 0) * (o[0] == '-' ? -1 : 1);
        }
        local = DateTime.SpecifyKind(dt - offset, DateTimeKind.Utc).ToLocalTime();
        return true;
    }
}
