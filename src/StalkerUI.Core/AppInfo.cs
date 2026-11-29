// GitHub Auto-Sync Test
using System.Reflection;

namespace StalkerUI;

public static class AppInfo
{
    /// <summary>Version der App (Major.Minor.Build.Revision), zentral in Directory.Build.props festgelegt.</summary>
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(AppInfo).Assembly.GetName().Version?.ToString() ?? "?";
}
