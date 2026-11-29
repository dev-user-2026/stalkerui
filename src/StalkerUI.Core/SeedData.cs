namespace StalkerUI;

public static class SeedData
{
    public static void EnsureDefaults() => Directory.CreateDirectory(AppPaths.DataDirectory);
}