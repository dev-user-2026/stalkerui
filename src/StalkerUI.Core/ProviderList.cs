using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace StalkerUI;

/// <summary>Eine MAC-Adresse aus provider.txt mit ihrem Ablaufdatum (leer = unbekannt).</summary>
public sealed record MacEntry(string Mac, DateTime? Expires)
{
    public bool IsExpired(DateTime now) => Expires is { } e && e <= now;
    public string ExpiresText => Expires is { } e ? e.ToString("d", Loc.Culture) : "–";
}

/// <summary>
/// provider.txt: erste Zeile = Portal-Adresse (z. B. http://marvelhd.eu:8080), danach je Zeile
/// „MAC, Ablaufdatum“ (z. B. „00:1A:79:00:05:88, September 25, 2026, 9:00 pm“).
/// </summary>
public sealed class ProviderList
{
    public string Portal { get; init; } = "";
    public List<MacEntry> Macs { get; init; } = new();

    static readonly Regex MacMatch = new(@"(?<mac>[0-9A-Fa-f]{2}(?:[:-][0-9A-Fa-f]{2}){5})(?:\s*[,;\t |]\s*(?<exp>.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex UrlMatch = new(@"(?<url>https?://[^\s""'<>]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex HostMatch = new(@"\b(?<host>(?:\d{1,3}(?:\.\d{1,3}){3}|[a-zA-Z0-9-]+(?:\.[a-zA-Z0-9-]+)+)(?::\d{2,5})?(?:/[^\s""'<>]*)?)\b", RegexOptions.CultureInvariant);
    static readonly string[] DateFormats =
    {
        "MMMM d, yyyy, h:mm tt", "MMMM d, yyyy, hh:mm tt", "MMMM d, yyyy h:mm tt", "MMMM d, yyyy",
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd", "dd.MM.yyyy HH:mm", "dd.MM.yyyy",
    };

    public static ProviderList Load()
    {
        var path = AppPaths.ProviderFile;
        return File.Exists(path) ? Parse(File.ReadAllText(path, Encoding.UTF8)) : new ProviderList();
    }

    public static ProviderList Parse(string text)
    {
        string portal = "";
        var macs = new List<MacEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in text.TrimStart('\uFEFF').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            if (portal.Length == 0)
            {
                var um = UrlMatch.Match(line);
                if (um.Success)
                    portal = um.Groups["url"].Value.TrimEnd('/');
                else if (!MacMatch.IsMatch(line))
                {
                    var hm = HostMatch.Match(line);
                    if (hm.Success)
                        portal = "http://" + hm.Groups["host"].Value.TrimEnd('/');
                }
            }

            foreach (Match m in Regex.Matches(line, @"(?<mac>[0-9A-Fa-f]{2}(?:[:-][0-9A-Fa-f]{2}){5})", RegexOptions.CultureInvariant))
            {
                var mac = m.Groups["mac"].Value.Replace('-', ':').ToUpperInvariant();
                if (!seen.Add(mac)) continue;
                DateTime? expires = null;
                var full = MacMatch.Match(line);
                var datePart = full.Success && full.Groups["exp"].Success ? full.Groups["exp"].Value.Trim() : "";
                if (datePart.Length > 0 && DateTime.TryParseExact(datePart, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d))
                    expires = d;
                macs.Add(new MacEntry(mac, expires));
            }
        }
        return new ProviderList { Portal = portal, Macs = macs };
    }

    public int ValidCount(DateTime now) => Macs.Count(m => !m.IsExpired(now));

    /// <summary>
    /// Reihenfolge der MAC-Adressen, die beim Verbinden der Reihe nach probiert werden: die gewählte (auch wenn abgelaufen),
    /// dann die zuletzt erfolgreiche, dann alle noch gültigen (längste Laufzeit zuerst; ohne Datum zuletzt). Gibt es gar keine
    /// gültige, werden die zuletzt abgelaufenen (höchstens 5) versucht.
    /// </summary>
    public List<MacEntry> Candidates(string chosen, string lastWorking, DateTime now)
    {
        var result = new List<MacEntry>();
        void Add(MacEntry? e) { if (e != null && !result.Any(r => r.Mac.Equals(e.Mac, StringComparison.OrdinalIgnoreCase))) result.Add(e); }

        MacEntry? Find(string mac) => string.IsNullOrWhiteSpace(mac) ? null : Macs.FirstOrDefault(m => m.Mac.Equals(mac.Trim(), StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(chosen))
            Add(Find(chosen) ?? new MacEntry(chosen.Trim().ToUpperInvariant(), null));
        if (!string.IsNullOrWhiteSpace(lastWorking))
        {
            var last = Find(lastWorking);
            if (last == null || !last.IsExpired(now))
                Add(last ?? new MacEntry(lastWorking.Trim().ToUpperInvariant(), null));
        }

        // Zuerst alle gültigen MACs (längste Laufzeit zuerst -> sofortiger Treffer!), danach restliche MACs
        foreach (var m in Macs.Where(m => !m.IsExpired(now)).OrderByDescending(m => m.Expires.HasValue).ThenByDescending(m => m.Expires))
            Add(m);
        foreach (var m in Macs.OrderByDescending(m => m.Expires.HasValue).ThenByDescending(m => m.Expires))
            Add(m);

        return result;
    }
}
