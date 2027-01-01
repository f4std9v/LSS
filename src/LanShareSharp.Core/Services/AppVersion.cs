using System.Reflection;

namespace LanShareSharp.Services;

/// <summary>应用版本号显示：省略末尾为 0 的 Build/Revision，例如 1.1.0.0 → "1.1"、1.1.2.0 → "1.1.2"。</summary>
public static class AppVersion
{
    /// <summary>当前 Core 程序集版本（WPF / CLI 共用同一版本号）。</summary>
    public static string Current { get; } = FromAssembly(typeof(AppVersion).Assembly);

    public static string FromAssembly(Assembly assembly) => Format(assembly.GetName().Version);

    public static string Format(Version? version)
    {
        if (version == null) return "1.0";

        var build = Math.Max(version.Build, 0);
        var revision = Math.Max(version.Revision, 0);

        if (revision > 0) return $"{version.Major}.{version.Minor}.{build}.{revision}";
        if (build > 0) return $"{version.Major}.{version.Minor}.{build}";
        return $"{version.Major}.{version.Minor}";
    }
}
