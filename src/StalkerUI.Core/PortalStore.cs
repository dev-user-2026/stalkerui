using System.Text;
using System.Text.Json;

namespace StalkerUI;

public sealed class PortalProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Portal";
    public string PortalUrl { get; set; } = "";
    public string MacsText { get; set; } = "";
    public string EpgUrl { get; set; } = "";
    public string PlaylistPath { get; set; } = "";
}

public static class PortalStore
{
    static string StorePath => Path.Combine(AppPaths.DataDirectory, "portals.json");

    public static List<PortalProfile> LoadAll(ConnectionSettings currentSettings)
    {
        try
        {
            if (File.Exists(StorePath))
            {
                var list = JsonSerializer.Deserialize<List<PortalProfile>>(File.ReadAllText(StorePath, Encoding.UTF8));
                if (list != null && list.Count > 0) return list;
            }
        }
        catch { }

        // Erstmigration aus bestehenden Settings + provider.txt
        var initial = new List<PortalProfile>();
        var existingProvider = File.Exists(AppPaths.ProviderFile) ? File.ReadAllText(AppPaths.ProviderFile, Encoding.UTF8) : "";
        var url = !string.IsNullOrWhiteSpace(currentSettings.PortalUrl) ? currentSettings.PortalUrl : ProviderList.Load().Portal;
        var macLines = existingProvider.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#') && System.Text.RegularExpressions.Regex.IsMatch(l, "^[0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5}"))
            .ToList();
        if (macLines.Count == 0 && !string.IsNullOrWhiteSpace(currentSettings.Mac))
            macLines.Add(currentSettings.Mac.Trim());

        if (!string.IsNullOrWhiteSpace(url))
        {
            var hostName = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "Standard-Portal";
            initial.Add(new PortalProfile
            {
                Name = hostName,
                PortalUrl = url.Trim(),
                MacsText = string.Join(Environment.NewLine, macLines),
                EpgUrl = ""
            });
            SaveAll(initial);
        }
        return initial;
    }

    public static void SaveAll(List<PortalProfile> portals)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        var json = JsonSerializer.Serialize(portals, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(StorePath, json, new UTF8Encoding(false));
    }

    public static PortalProfile? GetActivePortal(ConnectionSettings s)
    {
        try
        {
            var all = LoadAll(s);
            return all.FirstOrDefault(p => p.PortalUrl.Trim().TrimEnd('/').Equals(s.PortalUrl.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
        }
        catch { return null; }
    }

    public static string GetEffectivePlaylistPath()
    {
        try
        {
            var s = ConnectionSettings.Load();
            var all = LoadAll(s);
            var active = all.FirstOrDefault(p => p.PortalUrl.Trim().TrimEnd('/').Equals(s.PortalUrl.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
            if (active != null && !string.IsNullOrWhiteSpace(active.PlaylistPath) && File.Exists(active.PlaylistPath))
                return active.PlaylistPath;
            if (all.Count > 1 && active != null && !ReferenceEquals(active, all[0]))
                return "";
        }
        catch { }
        return AppPaths.PlaylistFile;
    }
    public static void ApplyToProviderFile(PortalProfile p)
    {
        var sb = new StringBuilder();
        sb.AppendLine(p.PortalUrl.Trim());
        foreach (var raw in (p.MacsText ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length > 0) sb.AppendLine(line);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.ProviderFile)!);
        File.WriteAllText(AppPaths.ProviderFile, sb.ToString(), new UTF8Encoding(false));
    }
}