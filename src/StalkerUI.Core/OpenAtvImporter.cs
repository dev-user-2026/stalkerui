using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace StalkerUI;

public sealed record ImportedSatBouquet(string Name, List<string> ChannelNames);

public static class OpenAtvImporter
{
    static string CacheFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StalkerUI", "sat_bouquets.json");

    public static List<ImportedSatBouquet> LoadSaved()
    {
        try
        {
            if (!File.Exists(CacheFile)) return new();
            var json = File.ReadAllText(CacheFile, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<ImportedSatBouquet>>(json) ?? new();
        }
        catch { return new(); }
    }

    public static void Save(List<ImportedSatBouquet> bouquets)
    {
        var dir = Path.GetDirectoryName(CacheFile)!;
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(bouquets, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(CacheFile, json, new UTF8Encoding(false));
    }

    public static bool IsFavoritesBouquetName(string name)
    {
        var n = (name ?? "").Trim();
        return n.Equals("Favourites (TV)", StringComparison.OrdinalIgnoreCase) ||
               n.Equals("Favourites", StringComparison.OrdinalIgnoreCase) ||
               n.Equals("Favorites", StringComparison.OrdinalIgnoreCase) ||
               n.Equals("Favoriten", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsExcludedBouquet(string name, string sref)
    {
        var n = name.Trim();
        if (n.Length == 0) return true;
        if (n.Equals("LastScanned", StringComparison.OrdinalIgnoreCase) ||
            n.Equals("Last Scanned", StringComparison.OrdinalIgnoreCase) ||
            n.Equals("lastsearch", StringComparison.OrdinalIgnoreCase))
            return true;
        if (sref.Contains("lastscanned", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    public static async Task<List<ImportedSatBouquet>> FetchFromReceiverAsync(string ip, string user, string pass)
    {
        var host = ip.Trim();
        if (!host.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !host.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            host = "http://" + host;
        host = host.TrimEnd('/');

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
        if (!string.IsNullOrWhiteSpace(user))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user.Trim()}:{pass ?? ""}"));
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }

        var result = new List<ImportedSatBouquet>();

        void ParseServiceArray(JsonElement arr, List<string> target)
        {
            foreach (var s in arr.EnumerateArray())
            {
                string sRef = s.TryGetProperty("servicereference", out var ssr) ? ssr.GetString() ?? "" : "";
                if (sRef.StartsWith("1:64:", StringComparison.OrdinalIgnoreCase)) continue;
                string cName = s.TryGetProperty("servicename", out var csn) ? csn.GetString() ?? "" : "";
                if (!string.IsNullOrWhiteSpace(cName) && !cName.Trim().Equals("<n/a>", StringComparison.OrdinalIgnoreCase) && !ChannelKey.IsMarker(cName))
                    target.Add(cName.Trim());
            }
        }

        try
        {
            var json = await http.GetStringAsync($"{host}/api/getallservices");
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("services", out var servicesArr) && servicesArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var b in servicesArr.EnumerateArray())
                {
                    string bName = b.TryGetProperty("servicename", out var sn) ? sn.GetString() ?? "" : "";
                    string bRef = b.TryGetProperty("servicereference", out var sr) ? sr.GetString() ?? "" : "";
                    if (IsExcludedBouquet(bName, bRef)) continue;

                    var channels = new List<string>();
                    if (b.TryGetProperty("subservices", out var subs) && subs.ValueKind == JsonValueKind.Array)
                        ParseServiceArray(subs, channels);

                    if (channels.Count > 0)
                        result.Add(new ImportedSatBouquet(bName.Trim(), channels));
                }
            }
        }
        catch when (result.Count == 0) { }

        if (result.Count == 0)
        {
            var bJson = await http.GetStringAsync($"{host}/api/bouquets");
            using var bDoc = JsonDocument.Parse(bJson);
            if (bDoc.RootElement.TryGetProperty("bouquets", out var bArr) && bArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in bArr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2) continue;
                    string bRef = item[0].GetString() ?? "";
                    string bName = item[1].GetString() ?? "";
                    if (IsExcludedBouquet(bName, bRef)) continue;

                    var sJson = await http.GetStringAsync($"{host}/api/getservices?sRef={Uri.EscapeDataString(bRef)}");
                    using var sDoc = JsonDocument.Parse(sJson);
                    var channels = new List<string>();
                    if (sDoc.RootElement.TryGetProperty("services", out var sArr) && sArr.ValueKind == JsonValueKind.Array)
                        ParseServiceArray(sArr, channels);

                    if (channels.Count > 0)
                        result.Add(new ImportedSatBouquet(bName.Trim(), channels));
                }
            }
        }

        Save(result);
        var globalEntries = new List<PlaylistEntry>();
        int gIdx = 1;
        foreach (var b in result)
        {
            if (IsFavoritesBouquetName(b.Name)) continue;
            foreach (var chName in b.ChannelNames)
            {
                var key = $"sat_{gIdx++}_{ChannelKey.CleanKey(chName)}";
                globalEntries.Add(new PlaylistEntry(chName, b.Name, $"http://127.0.0{key}", key, "", ""));
            }
        }
        if (globalEntries.Count > 0)
            PortalStore.SaveGlobalPlaylistEntries(globalEntries);
        return result;
    }
}