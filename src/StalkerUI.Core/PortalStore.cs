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
    public bool SortBouquets { get; set; } = true;
    public int ListMode { get; set; } = 0; // 0 = PortalGenres, 1 = PortalPlaylist, 2 = GlobalPlaylist
    public Dictionary<int, string> ModeLastBouquet { get; set; } = new();
    public Dictionary<int, string> ModeLastChannel { get; set; } = new();
}
public static class PortalUrlHelper { public static bool IsLocalPortal(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.IsLoopback || System.Net.IPAddress.TryParse(u.Host, out var ip) && (ip.GetAddressBytes() is [10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..])); }

public static class PortalStore
{
    static string StorePath => Path.Combine(AppPaths.DataDirectory, "portals.json");
    static string PlaylistJsonPath(string portalId) => Path.Combine(AppPaths.CacheDirectory, $"playlist-{portalId}.json");
    static string GlobalPlaylistJsonPath => Path.Combine(AppPaths.CacheDirectory, "global-playlist.json");

    public static void SaveGlobalPlaylistEntries(IReadOnlyList<PlaylistEntry> entries)
    {
        Directory.CreateDirectory(AppPaths.CacheDirectory);
        File.WriteAllText(GlobalPlaylistJsonPath, JsonSerializer.Serialize(entries), new UTF8Encoding(false));
    }

    public static List<PlaylistEntry> LoadGlobalPlaylistEntries()
    {
        try
        {
            if (File.Exists(GlobalPlaylistJsonPath))
                return JsonSerializer.Deserialize<List<PlaylistEntry>>(File.ReadAllText(GlobalPlaylistJsonPath, Encoding.UTF8)) ?? new List<PlaylistEntry>();
        }
        catch { }
        return new List<PlaylistEntry>();
    }

    public static bool HasGlobalPlaylist() => LoadGlobalPlaylistEntries().Count > 0;
    public static bool HasPortalPlaylist(PortalProfile? p) => p != null && LoadOwnPortalPlaylistEntries(p).Count > 0;

    public static List<PlaylistEntry> LoadOwnPortalPlaylistEntries(PortalProfile active)
    {
        try
        {
            if (File.Exists(PlaylistJsonPath(active.Id)))
                return JsonSerializer.Deserialize<List<PlaylistEntry>>(File.ReadAllText(PlaylistJsonPath(active.Id), Encoding.UTF8)) ?? new List<PlaylistEntry>();
        }
        catch { }
        if (!string.IsNullOrWhiteSpace(active.PlaylistPath) && File.Exists(active.PlaylistPath))
        {
            var parsed = Playlist.Parse(File.ReadAllText(active.PlaylistPath, Encoding.UTF8));
            if (parsed.Count > 0) SavePlaylistEntries(active.Id, parsed);
            return parsed;
        }
        return new List<PlaylistEntry>();
    }

    public static int ResolveEffectiveListMode(PortalProfile? active)
    {
        if (active == null) return HasGlobalPlaylist() ? 2 : 0;
        if (active.ListMode == 1 && HasPortalPlaylist(active)) return 1;
        if (active.ListMode == 2 && HasGlobalPlaylist()) return 2;
        return 0;
    }

    public static void SetPortalListMode(ConnectionSettings s, int mode)
    {
        var portals = LoadAll(s);
        var active = portals.FirstOrDefault(p => p.PortalUrl.Trim().TrimEnd('/').Equals(s.PortalUrl.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
        if (active == null) return;
        active.ListMode = mode;
        SaveAll(portals);
    }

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

        var initial = new List<PortalProfile>();
        var url = currentSettings.PortalUrl?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(url)) return initial;

        var macLines = new List<string>();
        if (!string.IsNullOrWhiteSpace(currentSettings.Mac)) macLines.Add(currentSettings.Mac.Trim());

        var hostName = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "Portal";
        initial.Add(new PortalProfile { Name = hostName, PortalUrl = url, MacsText = string.Join(Environment.NewLine, macLines), SortBouquets = !PortalUrlHelper.IsLocalPortal(url) });
        SaveAll(initial);
        return initial;
    }

    public static void SaveAll(List<PortalProfile> portals)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(portals, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
    }

    public static PortalProfile? GetActivePortal(ConnectionSettings s)
    {
        try { return LoadAll(s).FirstOrDefault(p => p.PortalUrl.Trim().TrimEnd('/').Equals(s.PortalUrl.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase)); }
        catch { return null; }
    }

    public static ProviderList LoadProvider(ConnectionSettings s)
    {
        var active = GetActivePortal(s);
        if (active == null) return new ProviderList();
        var sb = new StringBuilder();
        sb.AppendLine(active.PortalUrl.Trim());
        if (!string.IsNullOrWhiteSpace(active.MacsText)) sb.AppendLine(active.MacsText);
        return ProviderList.Parse(sb.ToString());
    }

    public static void SavePlaylistEntries(string portalId, IReadOnlyList<PlaylistEntry> entries)
    {
        if (string.IsNullOrWhiteSpace(portalId)) return;
        Directory.CreateDirectory(AppPaths.CacheDirectory);
        File.WriteAllText(PlaylistJsonPath(portalId), JsonSerializer.Serialize(entries), new UTF8Encoding(false));
    }

    public static void DeletePlaylistEntries(string portalId)
    {
        try { if (!string.IsNullOrWhiteSpace(portalId) && File.Exists(PlaylistJsonPath(portalId))) File.Delete(PlaylistJsonPath(portalId)); } catch { }
    }

    public static List<PlaylistEntry> LoadPlaylistEntries(ConnectionSettings s)
    {
        var active = GetActivePortal(s);
        int mode = ResolveEffectiveListMode(active);
        if (mode == 2) return LoadGlobalPlaylistEntries();
        if (mode == 1 && active != null) return LoadOwnPortalPlaylistEntries(active);
        return new List<PlaylistEntry>();
    }

    public static string GetPlaylistSignature(ConnectionSettings s)
    {
        var active = GetActivePortal(s);
        int mode = ResolveEffectiveListMode(active);
        try
        {
            if (mode == 2)
            {
                var gfi = new FileInfo(GlobalPlaylistJsonPath);
                return gfi.Exists ? $"global-{gfi.Length}-{gfi.LastWriteTimeUtc.Ticks}" : "";
            }
            if (mode == 1 && active != null)
            {
                var fi = new FileInfo(PlaylistJsonPath(active.Id));
                if (fi.Exists) return $"portal-{fi.Length}-{fi.LastWriteTimeUtc.Ticks}";
                if (!string.IsNullOrWhiteSpace(active.PlaylistPath) && File.Exists(active.PlaylistPath))
                {
                    var orig = new FileInfo(active.PlaylistPath);
                    return $"portal-{orig.Length}-{orig.LastWriteTimeUtc.Ticks}";
                }
            }
        }
        catch { }
        return "";
    }

    public static void SavePortalChannelState(ConnectionSettings s, int mode, string bouquetRef, string channelRef)
    {
        var portals = LoadAll(s);
        var active = portals.FirstOrDefault(p => p.PortalUrl.Trim().TrimEnd('/').Equals(s.PortalUrl.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
        if (active == null) return;
        active.ModeLastBouquet ??= new();
        active.ModeLastChannel ??= new();
        if (!string.IsNullOrEmpty(bouquetRef)) active.ModeLastBouquet[mode] = bouquetRef;
        if (!string.IsNullOrEmpty(channelRef)) active.ModeLastChannel[mode] = channelRef;
        SaveAll(portals);
    }

    public static (string Bouquet, string Channel) LoadPortalChannelState(ConnectionSettings s, int mode)
    {
        var active = GetActivePortal(s);
        if (active == null) return (s.LastBouquet, s.LastChannel);
        string b = active.ModeLastBouquet != null && active.ModeLastBouquet.TryGetValue(mode, out var bv) ? bv : "";
        string ch = active.ModeLastChannel != null && active.ModeLastChannel.TryGetValue(mode, out var cv) ? cv : "";
        return (b, ch);
    }

    public static void ApplyToProviderFile(PortalProfile p) { }
}