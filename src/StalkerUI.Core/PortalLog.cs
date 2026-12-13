using System.Text;

namespace StalkerUI;

public static class PortalLog
{
    const string HelperDir = @"C:\MyProjects\Development\_dev_user_2026\Stalker\stalkerui-helper";
    static readonly object Sync = new();
    static readonly HashSet<string> InitializedFiles = new(StringComparer.OrdinalIgnoreCase);

    static string TargetDir => Directory.Exists(HelperDir) ? HelperDir : AppPaths.DataDirectory;

    public static void ResetSession()
    {
        lock (Sync)
        {
            InitializedFiles.Clear();
            try
            {
                if (Directory.Exists(TargetDir))
                    foreach (var f in Directory.GetFiles(TargetDir, "*.log"))
                        if (!Path.GetFileName(f).Equals("build.log", StringComparison.OrdinalIgnoreCase) &&
                            !Path.GetFileName(f).Equals("error.log", StringComparison.OrdinalIgnoreCase))
                            try { File.Delete(f); } catch { }
            }
            catch { }
        }
    }

    public static string FilePathFor(string portalUrl)
    {
        var s = (portalUrl ?? "").Trim();
        if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) s = s[8..];
        else if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) s = s[7..];
        foreach (var suffix in new[] { "/portal.php", "/server/load.php", "/stalker_portal", "/c" })
            if (s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) s = s[..^suffix.Length];
        s = s.TrimEnd('/');
        if (s.Length == 0) s = "unknown_portal";
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(s.Select(ch => invalid.Contains(ch) || ch == ':' || ch == '/' || ch == '\\' ? '_' : ch).ToArray());
        return Path.Combine(TargetDir, clean + ".log");
    }

    public static void Write(string portalUrl, string line)
    {
        lock (Sync)
        {
            try
            {
                var path = FilePathFor(portalUrl);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {line}{Environment.NewLine}";
                if (InitializedFiles.Add(path))
                    File.WriteAllText(path, entry, new UTF8Encoding(false));
                else
                    File.AppendAllText(path, entry, new UTF8Encoding(false));
            }
            catch { }
        }
    }
}