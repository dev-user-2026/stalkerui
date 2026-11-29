namespace StalkerUI;

public static class AppLog
{
    public static string FilePath => AppPaths.LogFile;

    public static void Clear() { try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { } }

    public static void Write(Exception ex) => Write(ex.ToString());

    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.AppendAllText(FilePath, $"[{DateTime.Now:s}] {message}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* Logging ist optional */ }
    }
}
