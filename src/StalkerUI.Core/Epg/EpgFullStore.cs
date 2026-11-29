using System.Text.Json;
namespace StalkerUI;
public sealed class EpgFullStore
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(4);
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public DateTime SavedAt { get; set; }
    public Dictionary<string, List<EpgEvent>> PortalEvents { get; set; } = new();
    public bool IsFresh => PortalEvents.Count > 0 && DateTime.Now - SavedAt <= MaxAge;
    static string FilePathFor(ConnectionSettings s)
    {
        var (h, port) = s.PortalHost;
        var host = new string(h.Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' ? ch : '_').ToArray());
        return Path.Combine(AppPaths.CacheDirectory, $"epg-full-{host}-{port}.json");
    }
    public static EpgFullStore? Load(ConnectionSettings s)
    {
        try
        {
            var path = FilePathFor(s);
            if (!File.Exists(path)) return null;
            var store = JsonSerializer.Deserialize<EpgFullStore>(File.ReadAllText(path));
            var (host, port) = s.PortalHost;
            return store != null && store.PortalEvents.Count > 0 && store.Host.Equals(host, StringComparison.OrdinalIgnoreCase) && store.Port == port ? store : null;
        }
        catch (Exception ex) { AppLog.Write(ex); return null; }
    }
    public void Save(ConnectionSettings s)
    {
        try
        {
            var (host, port) = s.PortalHost;
            Host = host; Port = port;
            var path = FilePathFor(s);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) { AppLog.Write(ex); }
    }
}