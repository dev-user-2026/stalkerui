using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StalkerUI;

/// <summary>Ein Kanal aus der Kanalliste des Portals.</summary>
public sealed record PortalChannel(string Id, string Name, string Cmd, string GenreId, int Number);

/// <summary>Anmeldung am Portal abgelehnt (ungültige/abgelaufene/gesperrte MAC).</summary>
public sealed class StalkerAuthException(string message) : Exception(message);

/// <summary>create_link wurde vom Portal abgelehnt (z. B. Limit erreicht, Sender nicht verfügbar).</summary>
public sealed class StalkerLinkException(string message) : Exception(message);

/// <summary>
/// Schlanker Client für das Stalker-/Ministra-Middleware-Protokoll (MAG-Portal): Handshake mit MAC-Adresse,
/// Profil, Kanalliste, EPG und create_link (aufgelöste Stream-Adresse).
/// </summary>
public sealed class StalkerClient : IDisposable
{
    const string UserAgent = "Mozilla/5.0 (QtEmbedded; U; Linux; C) AppleWebKit/533.3 (KHTML, like Gecko) MAG200 stbapp ver: 2 rev: 250 Safari/533.3";
    public const string StreamUserAgent = "Lavf/58.76.100";

    static readonly HttpClient SharedHttp = new(new SocketsHttpHandler { UseCookies = false, AutomaticDecompression = DecompressionMethods.All, MaxConnectionsPerServer = 16, PooledConnectionLifetime = TimeSpan.FromMinutes(2) }) { Timeout = Timeout.InfiniteTimeSpan };
    readonly HttpClient _http;
    readonly string _origin;                 // z. B. http://marvelhd.eu:8080
    readonly string[] _loadCandidates;       // mögliche Adressen der Schnittstelle
    string _loadUrl = "";
    public string LoadUrl { get => _loadUrl; set => _loadUrl = value ?? ""; }
    public Dictionary<string, string> CachedGenres { get; private set; } = new();
    public List<string> CachedCensoredIds { get; private set; } = new();
    string _token = "";
    List<MacEntry> _candidates = new();
    int _index = -1;

    public string Mac { get; private set; } = "";
    public MacEntry? ActiveEntry => _index >= 0 && _index < _candidates.Count ? _candidates[_index] : null;
    public Uri Portal { get; }
    /// <summary>Kontoinfo des Portals (Ablauf/Tarif), soweit mitgeteilt.</summary>
    public string AccountText { get; private set; } = "";
    public int CandidateCount => _candidates.Count;

    public StalkerClient(string portalUrl)
    {
        var url = (portalUrl ?? "").Trim();
        if (!url.Contains("://")) url = "http://" + url;
        url = url.TrimEnd('/');

        // Eingabe darf auch die komplette Adresse der Schnittstelle oder des Web-Portals („…/c/“) sein
        string? explicitLoad = null;
        foreach (var suffix in new[] { "/portal.php", "/server/load.php" })
            if (url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { explicitLoad = url; url = url[..^suffix.Length]; break; }
        if (url.EndsWith("/c", StringComparison.OrdinalIgnoreCase)) url = url[..^2];
        if (url.EndsWith("/stalker_portal", StringComparison.OrdinalIgnoreCase)) url = url[..^"/stalker_portal".Length];

        Portal = new Uri(url);
        _origin = url;
        _loadCandidates = explicitLoad != null
            ? new[] { explicitLoad }
            : new[] { url + "/portal.php", url + "/stalker_portal/server/load.php", url + "/server/load.php" };

        _http = SharedHttp;
    }

    public void Dispose() { }

    // ───────────── Anmeldung ─────────────

    /// <summary>
    /// Meldet sich mit der ersten funktionierenden MAC-Adresse der Liste an. <paramref name="progress"/> erhält (Eintrag, Nr., Anzahl).
    /// Wirft eine <see cref="InvalidOperationException"/>, wenn keine MAC angenommen wird.
    /// </summary>
    public async Task ConnectAsync(IReadOnlyList<MacEntry> candidates, Action<MacEntry, int, int>? progress = null, int maxTries = 500, Action<string>? log = null)
    {
        _candidates = candidates.ToList();
        _index = -1;
        Exception? last = null;
        int limit = Math.Min(_candidates.Count, maxTries);
        int tries = 0;

        for (int i = 0; i < limit; i++)
        {
            tries++;
            var entry = _candidates[i];
            progress?.Invoke(entry, i + 1, limit);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await AuthenticateAsync(entry.Mac, fast: true);
                sw.Stop();
                log?.Invoke($"[CONNECT {i + 1:D3}/{limit:D3}] {entry.Mac} | Dauer: {sw.Elapsed.TotalSeconds:F2}s | VERBUNDEN ({CachedGenres.Count} Genres)");
                _index = i;
                return;
            }
            catch (Exception ex)
            {
                sw.Stop();
                log?.Invoke($"[CONNECT {i + 1:D3}/{limit:D3}] {entry.Mac} | Dauer: {sw.Elapsed.TotalSeconds:F2}s | ABGELEHNT ({ex.GetBaseException().Message})");
                last = ex;
            }
        }
        throw new InvalidOperationException(Loc.T("err_no_mac", tries, last?.GetBaseException().Message ?? "–"), last);
    }

    /// <summary>Wechselt zur nächsten MAC der Kandidatenliste, die sich anmelden lässt (nach einem fehlgeschlagenen create_link).</summary>
    public async Task<bool> RotateAsync(int maxTries = 6)
    {
        if (_candidates.Count < 2) return false;
        int start = Math.Max(0, _index);
        for (int step = 1; step <= Math.Min(maxTries, _candidates.Count - 1); step++)
        {
            int i = (start + step) % _candidates.Count;
            try
            {
                await AuthenticateAsync(_candidates[i].Mac, fast: i > 0);
                _index = i;
                return true;
            }
            catch { /* nächste MAC */ }
        }
        return false;
    }

    /// <summary>Erneute Anmeldung mit derselben MAC (Token abgelaufen).</summary>
    public Task ReauthAsync() => AuthenticateAsync(Mac);

    public Task AuthenticateSingleAsync(string mac, bool fast = true) => AuthenticateAsync(mac, fast);
    async Task AuthenticateAsync(string mac, bool fast = false)
    {
        Mac = mac;
        _token = "";

        // 1. Handshake (ermittelt nebenbei die richtige Schnittstellen-Adresse)
        JsonElement? hs = null;
        Exception? lastError = null;
        var urls = _loadUrl.Length > 0 ? new[] { _loadUrl } : _loadCandidates;
        for (int uIdx = 0; uIdx < urls.Length; uIdx++)
        {
            var url = urls[uIdx];
            try
            {
                var to = _loadUrl.Length > 0 ? TimeSpan.FromMilliseconds(2500) : (uIdx == 0 ? TimeSpan.FromSeconds(6) : TimeSpan.FromMilliseconds(2000));
                var root = await RequestAsync(url, "stb", "handshake", "", authorize: false, to);
                if (root.ValueKind == JsonValueKind.Object)
                {
                    _loadUrl = url;
                    if (root.TryGetProperty("js", out var js) && js.ValueKind == JsonValueKind.Object && Str(js, "token").Length > 0) { hs = js; break; }
                }
                lastError = new StalkerAuthException(Loc.T("err_handshake"));
            }
            catch (Exception ex) { lastError = ex; }
        }
        if (hs == null) throw lastError ?? new StalkerAuthException(Loc.T("err_handshake"));

        _token = Str(hs.Value, "token");

        // 2. Profil bestätigen
        var profile = await GetAsync("stb", "get_profile",
            "&auth_second_step=1&hw_version_2=1635b1c3e68859923ab3bb72192e089f66e7dd9e",
            fast ? TimeSpan.FromMilliseconds(2500) : TimeSpan.FromSeconds(8));
        if (profile.ValueKind is JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined)
            throw new StalkerAuthException(Loc.T("err_mac_rejected"));

        // 3. Kontoinfo (optional) – Ablauf/Tarif
        AccountText = "";
        try
        {
            var acc = await GetAsync("account_info", "get_main_info", "");
            AccountText = FirstNonEmpty(Str(acc, "end_date"), Str(acc, "phone"), Str(acc, "expire_billing_date"));
        }
        catch { /* optional */ }

        // 4. Zugangsprüfung: eine MAC ohne Berechtigung bekommt keine Genre-Liste
        var genres = await GetAsync("itv", "get_genres", "");
        bool hasGenres = genres.ValueKind == JsonValueKind.Array ? genres.GetArrayLength() > 0
                       : genres.ValueKind == JsonValueKind.Object && genres.EnumerateObject().Any();
        if (!hasGenres) throw new StalkerAuthException(Loc.T("err_mac_no_access"));
    }

    // ───────────── HTTP ─────────────

    async Task<JsonElement> RequestAsync(string loadUrl, string type, string action, string extra, bool authorize, TimeSpan timeout, bool usePost = false, string? referer = null)
    {
        var query = $"type={type}&action={action}{extra}&JsHttpRequest=1-xml";
        var url = usePost ? loadUrl : $"{loadUrl}?{query}";
        PortalLog.Write(_origin, $"{(usePost ? "POST" : "GET")} [{Mac}] {url}{(usePost ? " -> " + query : "")}");
        using var req = new HttpRequestMessage(usePost ? HttpMethod.Post : HttpMethod.Get, url);
        if (usePost)
            req.Content = new StringContent(query, Encoding.UTF8, "application/x-www-form-urlencoded");
        req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        req.Headers.TryAddWithoutValidation("X-User-Agent", "Model: MAG250; Link: WiFi");
        req.Headers.TryAddWithoutValidation("Accept", "*/*");
        req.Headers.TryAddWithoutValidation("Cookie", $"mac={Uri.EscapeDataString(Mac)}; stb_lang=en; timezone=Europe/Amsterdam;");
        if (!string.IsNullOrEmpty(referer)) req.Headers.TryAddWithoutValidation("Referer", referer);
        if (authorize && _token.Length > 0) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);

        using var cts = new CancellationTokenSource(timeout);
        try
        {
            using var resp = await _http.SendAsync(req, cts.Token);
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new StalkerAuthException(Loc.T("err_auth"));
            resp.EnsureSuccessStatusCode();

            var text = (await resp.Content.ReadAsStringAsync(cts.Token)).TrimStart('\uFEFF').Trim();
            if (text.Length == 0) throw new InvalidOperationException(Loc.T("err_empty_answer"));
            if (text.Contains("Authorization failed", StringComparison.OrdinalIgnoreCase) && !text.StartsWith('{'))
                throw new StalkerAuthException(Loc.T("err_auth"));
            try
            {
                using var doc = JsonDocument.Parse(text);
                return doc.RootElement.Clone();
            }
            catch (JsonException) { throw new InvalidOperationException(Loc.T("err_not_json")); }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            throw new TimeoutException(Loc.T("err_timeout"));
        }
    }

    /// <summary>Anfrage mit Anmeldung; gibt den Inhalt von „js“ zurück.</summary>
    async Task<JsonElement> GetAsync(string type, string action, string extra, TimeSpan? timeout = null)
    {
        if (_loadUrl.Length == 0) throw new InvalidOperationException(Loc.T("msg_not_connected"));
        var root = await RequestAsync(_loadUrl, type, action, extra, authorize: true, timeout ?? TimeSpan.FromSeconds(15));
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("js", out var js) ? js : default;
    }

    // ───────────── Kanäle ─────────────

    /// <summary>Alle Kanäle des Portals (get_all_channels, sonst seitenweise get_ordered_list).</summary>
    public async Task<List<PortalChannel>> GetAllChannelsAsync()
    {
        try
        {
            var js = await GetAsync("itv", "get_all_channels", "", TimeSpan.FromSeconds(45));
            var list = ParseChannels(js);
            if (list.Count > 0) return list;
        }
        catch (StalkerAuthException) { throw; }
        catch { /* Variante nicht unterstützt: seitenweise laden */ }

        return await GetOrderedListAsync("*");
    }

    /// <summary>Kanäle eines Genres (oder „*“ = alle) seitenweise über get_ordered_list.</summary>
    public async Task<List<PortalChannel>> GetOrderedListAsync(string genre, int maxPages = 400)
    {
        var all = new List<PortalChannel>();
        int total = int.MaxValue;
        for (int page = 1; page <= maxPages && all.Count < total; page++)
        {
            var js = await GetAsync("itv", "get_ordered_list", $"&genre={Uri.EscapeDataString(genre)}&force_ch_link_check=&fav=0&sortby=number&hd=0&p={page}", TimeSpan.FromSeconds(30));
            var chunk = ParseChannels(js);
            if (chunk.Count == 0) break;
            all.AddRange(chunk);
            if (js.ValueKind == JsonValueKind.Object)
            {
                double items = Num(js, "total_items");
                if (items > 0) total = (int)items;
            }
        }
        return all;
    }

    /// <summary>
    /// Kanäle, die get_all_channels oft auslässt (z. B. jugendgefährdende/„censored“ Genres): get_ordered_list über alle Genres
    /// sowie über jedes als „censored“ bzw. Erwachsenen-Genre gekennzeichnete Genre.
    /// </summary>
    public async Task<List<PortalChannel>> GetExtraChannelsAsync()
    {
        var result = new List<PortalChannel>();
        var seen = new HashSet<string>();
        void Add(List<PortalChannel> l) { foreach (var p in l) if (seen.Add(p.Id + "|" + p.Cmd)) result.Add(p); }

        try { Add(await GetOrderedListAsync("*")); }
        catch (StalkerAuthException) { throw; }
        catch (Exception ex) { AppLog.Write(ex); }

        List<string> genres;
        try { genres = await GetCensoredGenreIdsAsync(); }
        catch (StalkerAuthException) { throw; }
        catch (Exception ex) { AppLog.Write(ex); genres = new List<string>(); }

        foreach (var g in genres)
        {
            try { Add(await GetOrderedListAsync(g)); }
            catch (StalkerAuthException) { throw; }
            catch (Exception ex) { AppLog.Write(ex); }
        }
        return result;
    }

    static readonly Regex AdultTitle = new(@"adult|xxx|18\+|erotik|porn", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public async Task<List<PortalChannel>> GetChannelsForGenresAsync(IReadOnlyDictionary<string, string> genres)
    {
        var result = new List<PortalChannel>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(IEnumerable<PortalChannel> list)
        {
            foreach (var c in list)
                if (seen.Add($"{c.GenreId}|{c.Id}|{c.Cmd}")) result.Add(c);
        }

        try { Add(await GetAllChannelsAsync()); } catch { }

        // Adult-/Censored-Genres gezielt nachladen (werden von get_all_channels oft ausgelassen)
        List<string> censored;
        try { censored = await GetCensoredGenreIdsAsync(); } catch { censored = new List<string>(); }
        foreach (var gid in censored)
        {
            try
            {
                var list = await GetOrderedListAsync(gid, maxPages: 25);
                Add(list.Select(c => string.IsNullOrWhiteSpace(c.GenreId) ? c with { GenreId = gid } : c));
            }
            catch { }
        }

        // Falls get_all_channels gar nichts geliefert hat, restliche Genres seitenweise abrufen
        if (result.Count == 0)
        {
            foreach (var gid in genres.Keys)
            {
                if (string.IsNullOrWhiteSpace(gid) || gid == "*") continue;
                try
                {
                    var list = await GetOrderedListAsync(gid, maxPages: 40);
                    Add(list.Select(c => string.IsNullOrWhiteSpace(c.GenreId) ? c with { GenreId = gid } : c));
                }
                catch { }
            }
        }
        return result;
    }
    public async Task<Dictionary<string, string>> GetGenresAsync()
    {
        if (CachedGenres.Count > 0) return new Dictionary<string, string>(CachedGenres);
        var map = new Dictionary<string, string>();
        try
        {
            var js = await GetAsync("itv", "get_genres", "");
            JsonElement arr = js;
            if (js.ValueKind == JsonValueKind.Object)
            {
                if (js.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array) arr = d;
                else if (js.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array) arr = g;
            }
            if (arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var g in arr.EnumerateArray())
                {
                    var id = Str(g, "id");
                    var title = Txt(Str(g, "title"));
                    if (id.Length > 0 && id != "*" && title.Length > 0)
                        map[id] = title;
                }
            }
        }
        catch (Exception ex) { AppLog.Write(ex); }
        return map;
    }
    async Task<List<string>> GetCensoredGenreIdsAsync()
    {
        if (CachedGenres.Count > 0) return CachedCensoredIds;
        var js = await GetAsync("itv", "get_genres", "");
        var ids = new List<string>();
        if (js.ValueKind != JsonValueKind.Array) return ids;
        foreach (var g in js.EnumerateArray())
        {
            var id = Str(g, "id");
            if (id.Length == 0 || id == "*") continue;
            if (Str(g, "censored") == "1" || AdultTitle.IsMatch(Str(g, "title"))) ids.Add(id);
        }
        return ids;
    }

    static List<PortalChannel> ParseChannels(JsonElement js)
    {
        var items = js.ValueKind == JsonValueKind.Array ? js
                  : js.ValueKind == JsonValueKind.Object && js.TryGetProperty("data", out var d) ? d : default;
        var list = new List<PortalChannel>();
        if (items.ValueKind != JsonValueKind.Array) return list;
        foreach (var c in items.EnumerateArray())
        {
            var id = Str(c, "id");
            var cmd = Str(c, "cmd");
            if (id.Length == 0 && cmd.Length == 0) continue;
            list.Add(new PortalChannel(id, Txt(Str(c, "name")), cmd, Str(c, "tv_genre_id"), (int)Num(c, "number")));
        }
        return list;
    }

    static readonly Regex CmdPrefix = new(@"^\s*\w+\s+(?=\w+://)", RegexOptions.CultureInvariant);

    /// <summary>cmd ohne Abspiel-Präfix („ffrt http://…“ → „http://…“).</summary>
    public static string StripCmd(string cmd) => CmdPrefix.Replace(cmd.Trim(), "");

    /// <summary>Löst ein cmd in die tatsächliche Stream-Adresse auf (create_link). <c>null</c>, wenn das Portal keine brauchbare Adresse liefert.</summary>
    public async Task<string?> CreateLinkAsync(string cmd)
    {
        var root = await RequestAsync(_loadUrl, "itv", "create_link",
            $"&cmd={Uri.EscapeDataString(cmd)}&series=0&forced_storage=0&disable_ad=0&download=0&force_ch_link_check=0",
            authorize: true, TimeSpan.FromSeconds(15), usePost: true, referer: _origin + "/c/index.html");
        var js = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("js", out var j) ? j : default;
        if (js.ValueKind != JsonValueKind.Object)
        {
            AppLog.Write($"create_link \"{cmd}\": unerwartete Antwort: {Raw(js)}");
            return null;
        }

        var error = Str(js, "error");
        var link = StripCmd(Str(js, "cmd"));
        if (link.Length == 0)
        {
            AppLog.Write($"create_link \"{cmd}\": kein Link; Antwort: {Raw(js)}");
            if (error.Length > 0) throw new StalkerLinkException(error);
            return null;
        }
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.IsLoopback || uri.Host == "localhost")
        {
            AppLog.Write($"create_link \"{cmd}\": Link nicht aufgelöst: {Raw(js)}");
            return null;
        }
        return link;
    }

    static string Raw(JsonElement js)
    {
        if (js.ValueKind == JsonValueKind.Undefined) return "(leer)";
        var t = js.GetRawText();
        return t.Length > 300 ? t[..300] + "…" : t;
    }

    /// <summary>Sitzung am Leben halten (Portal erwartet gelegentlich Rückmeldung des „Geräts“).</summary>
    public async Task KeepAliveAsync() =>
        await GetAsync("watchdog", "get_events", "&cur_play_type=1&event_active_id=0", TimeSpan.FromSeconds(10));

    // ───────────── EPG ─────────────

    public async Task<List<EpgEvent>> GetShortEpgAsync(string channelId, int size = 20)
    {
        var js = await GetAsync("itv", "get_short_epg", $"&ch_id={Uri.EscapeDataString(channelId)}&count={size}&size={size}");
        return ParseEvents(js).OrderBy(e => e.Start).ToList();
    }

    /// <summary>EPG aller Kanäle für die nächsten Stunden (get_epg_info): Portal-ID → Sendungen.</summary>
    public async Task<Dictionary<string, List<EpgEvent>>> GetEpgBulkAsync(int periodHours = 4)
    {
        var js = await GetAsync("itv", "get_epg_info", $"&period={periodHours}", TimeSpan.FromSeconds(45));
        var map = new Dictionary<string, List<EpgEvent>>();
        var data = js.ValueKind == JsonValueKind.Object && js.TryGetProperty("data", out var d) ? d : js;
        if (data.ValueKind != JsonValueKind.Object) return map;
        foreach (var p in data.EnumerateObject())
        {
            var events = ParseEvents(p.Value).OrderBy(e => e.Start).ToList();
            if (events.Count > 0) map[p.Name] = events;
        }
        return map;
    }

    static List<EpgEvent> ParseEvents(JsonElement js)
    {
        var list = new List<EpgEvent>();
        var arr = js.ValueKind == JsonValueKind.Array ? js
                : js.ValueKind == JsonValueKind.Object && js.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array ? d : default;
        if (arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in arr.EnumerateArray())
        {
            var title = Txt(Str(e, "name"));
            if (string.IsNullOrWhiteSpace(title)) continue;

            DateTime? start = null, end = null;
            long ts = (long)Num(e, "start_timestamp"), te = (long)Num(e, "stop_timestamp");
            bool hasStrStart = TryTime(Str(e, "time"), out var sStr);
            bool hasStrEnd = TryTime(Str(e, "time_to"), out var eStr);
            if (ts > 0)
            {
                start = DateTimeOffset.FromUnixTimeSeconds(ts).LocalDateTime;
                if (hasStrStart)
                {
                    var diffH = Math.Round((sStr - start.Value).TotalHours);
                    if (Math.Abs(diffH) >= 1 && Math.Abs(diffH) <= 4 && Math.Abs((sStr - start.Value).TotalMinutes - diffH * 60) <= 5)
                        start = sStr;
                }
            }
            else if (hasStrStart) start = sStr;

            if (te > 0)
            {
                end = DateTimeOffset.FromUnixTimeSeconds(te).LocalDateTime;
                if (hasStrEnd)
                {
                    var diffH = Math.Round((eStr - end.Value).TotalHours);
                    if (Math.Abs(diffH) >= 1 && Math.Abs(diffH) <= 4 && Math.Abs((eStr - end.Value).TotalMinutes - diffH * 60) <= 5)
                        end = eStr;
                }
            }
            else if (hasStrEnd) end = eStr;
            else if (start != null && Num(e, "duration") > 0) end = start.Value.AddSeconds(Num(e, "duration"));
            if (start == null || end == null || end <= start) continue;

            var desc = Newlines(Txt(Str(e, "descr")));
            list.Add(new EpgEvent(start.Value, end.Value - start.Value, title, desc));
        }
        var sorted = list.OrderBy(x => x.Start).ThenByDescending(x => x.Duration).ToList();
        var clean = new List<EpgEvent>(sorted.Count);
        foreach (var ev in sorted)
        {
            if (clean.Count > 0)
            {
                var prev = clean[^1];
                if (ev.Start >= prev.Start && ev.End <= prev.End) continue;
                if (ev.Start < prev.End)
                    clean[^1] = prev with { Duration = ev.Start - prev.Start };
            }
            if (ev.Duration > TimeSpan.Zero) clean.Add(ev);
        }
        return clean;
    }

    static bool TryTime(string s, out DateTime t) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t);

    // ───────────── Helfer ─────────────

    static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    static string FirstNonEmpty(params string[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

    static string Txt(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        if (s.IndexOf('&') >= 0)
        {
            for (int i = 0; i < 3; i++)
            {
                var decoded = WebUtility.HtmlDecode(s);
                if (decoded == s) break;
                s = decoded;
            }
        }
        return s
            .Replace("\u0091", "'").Replace("\u0092", "'")
            .Replace("\u0093", "\"").Replace("\u0094", "\"")
            .Replace("\u0096", "–").Replace("\u0097", "—")
            .Replace("â€™", "'").Replace("â€˜", "'")
            .Replace("â€œ", "\"").Replace("â€ž", "\"")
            .Replace("â€“", "–").Replace("â€”", "—");
    }

    static string Newlines(string s)
    {
        if (s.Length == 0) return s;
        s = s.Replace("\\r\\n", "\n").Replace("\\n", "\n").Replace("\\r", "\n").Replace("\r\n", "\n").Replace('\r', '\n');
        return s.Replace("\n", "\r\n");
    }

    static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString() ?? "",
                JsonValueKind.Number => v.GetRawText(),
                _ => "",
            }
            : "";

    static double Num(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return 0;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        if (v.ValueKind == JsonValueKind.String)
        {
            var t = new string(v.GetString()!.Where(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
        }
        return 0;
    }
}
