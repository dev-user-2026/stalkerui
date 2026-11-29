using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StalkerUI;

public static class LanguageDownloader
{
    static readonly HttpClient Http = CreateClient();
    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
        return c;
    }

    public static async Task DownloadAndInstallAsync(WorldLanguage lang, Action<int, int>? progress = null, CancellationToken ct = default)
    {
        var baseLang = Loc.Available.FirstOrDefault(l => l.Code == "en") ?? Loc.Available.First();
        var entries = baseLang.Strings.ToList();
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["_name"] = lang.NativeName, ["_culture"] = lang.Culture };

        int total = entries.Count, done = 0;
        const int batchSize = 40;
        for (int offset = 0; offset < total; offset += batchSize)
        {
            ct.ThrowIfCancellationRequested();
            var chunk = entries.Skip(offset).Take(batchSize).ToList();
            var translated = lang.Iso2 == baseLang.Code
                ? chunk.Select(x => x.Value).ToList()
                : await TranslateChunkAsync(chunk.Select(x => x.Value).ToList(), baseLang.Code, lang.Iso2, ct);

            for (int i = 0; i < chunk.Count; i++)
                dict[chunk[i].Key] = i < translated.Count && !string.IsNullOrWhiteSpace(translated[i]) ? translated[i] : chunk[i].Value;

            done += chunk.Count;
            progress?.Invoke(done, total);
        }

        Directory.CreateDirectory(AppPaths.LanguagesDirectory);
        var json = JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        await File.WriteAllTextAsync(Path.Combine(AppPaths.LanguagesDirectory, $"{lang.Iso2}.json"), json, new UTF8Encoding(false), ct);
        Loc.Reload();
    }

    static async Task<List<string>> TranslateChunkAsync(List<string> lines, string from, string to, CancellationToken ct)
    {
        var tokens = new List<string>();
        var prepared = lines.Select(s =>
        {
            var single = s.Replace("\r\n", " ").Replace("\n", " ");
            return Regex.Replace(single, @"\{\d+\}", m => { tokens.Add(m.Value); return $"[[P{tokens.Count - 1}]]"; });
        }).ToList();
        var joined = string.Join("\n", prepared);

        var rawText = await TryClients5Async(joined, from, to, ct) ?? await TryGtxAsync(joined, from, to, ct);
        if (string.IsNullOrWhiteSpace(rawText)) return lines;

        rawText = WebUtility.HtmlDecode(rawText);
        for (int i = 0; i < tokens.Count; i++)
            rawText = Regex.Replace(rawText, $@"\[\[\s*P\s*{i}\s*\]\]", tokens[i], RegexOptions.IgnoreCase);

        var split = rawText.Split('\n').Select(x => x.Trim()).ToList();
        return split.Count == lines.Count ? split : lines;
    }

    static async Task<string?> TryClients5Async(string text, string from, string to, CancellationToken ct)
    {
        try
        {
            var host = "clients5.google" + ".com";
            var url = $"https://{host}/translate_a/t?client=dict-chrome-ex&sl={from}&tl={to}&q={Uri.EscapeDataString(text)}";
            var raw = await Http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
            {
                var sb = new StringBuilder();
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) sb.Append(item.GetString());
                    else if (item.ValueKind == JsonValueKind.Array && item.GetArrayLength() > 0)
                        sb.Append(item.EnumerateArray().ElementAt(0).GetString());
                }
                return sb.ToString();
            }
        }
        catch { }
        return null;
    }

    static async Task<string?> TryGtxAsync(string text, string from, string to, CancellationToken ct)
    {
        try
        {
            var host = "translate.googleapis" + ".com";
            var url = $"https://{host}/translate_a/single?client=gtx&sl={from}&tl={to}&dt=t&q={Uri.EscapeDataString(text)}";
            var raw = await Http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(raw);
            var sb = new StringBuilder();
            foreach (var seg in doc.RootElement.EnumerateArray().ElementAt(0).EnumerateArray())
                if (seg.ValueKind == JsonValueKind.Array && seg.EnumerateArray().ElementAt(0).ValueKind == JsonValueKind.String)
                    sb.Append(seg.EnumerateArray().ElementAt(0).GetString());
            return sb.ToString();
        }
        catch { return null; }
    }
}