using System.IO;
using Microsoft.Win32;

namespace LanShareSharp.Services;

/// <summary>
/// Windows 开机自启动：写入当前用户注册表 Run 项（HKCU，无需管理员权限），
/// 启动命令附带 --minimized，使应用开机后直接隐藏到系统托盘并启动已启用的共享。
/// </summary>
public sealed class StartupService
{
    public const string MinimizedArgument = "--minimized";

    private readonly string _subKeyPath;
    private readonly string _valueName;

    public StartupService(
        string subKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run",
        string valueName = "LanShareSharp")
    {
        _subKeyPath = subKeyPath;
        _valueName = valueName;
    }

    public string SubKeyPath => _subKeyPath;
    public string ValueName => _valueName;

    public bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_subKeyPath, writable: false);
            return key?.GetValue(_valueName) is string command && !string.IsNullOrWhiteSpace(command);
        }
        catch
        {
            return false;
        }
    }

    public string? GetCommand()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_subKeyPath, writable: false);
            return key?.GetValue(_valueName) as string;
        }
        catch
        {
            return null;
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled) Enable();
        else Disable();
    }

    public void Enable()
    {
        // 不用 Assembly.Location：单文件发布时它返回空字符串，GetCommandLineArgs()[0] 始终是入口路径
        var entryPath = Environment.GetCommandLineArgs().FirstOrDefault();
        var command = BuildStartupCommand(Environment.ProcessPath, entryPath);
        using var key = Registry.CurrentUser.CreateSubKey(_subKeyPath, writable: true)
            ?? throw new InvalidOperationException("无法打开开机启动注册表项");
        key.SetValue(_valueName, command, RegistryValueKind.String);
    }

    public void Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_subKeyPath, writable: true);
        key?.DeleteValue(_valueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// 生成启动命令行。正常 apphost / 单文件发布时 processPath 即 LanShareSharp.exe；
    /// 通过 dotnet 运行（dotnet LanShareSharp.dll）时补上入口 dll。
    /// </summary>
    public static string BuildStartupCommand(string? processPath, string? entryDllPath)
    {
        var exe = string.IsNullOrWhiteSpace(processPath) ? "LanShareSharp.exe" : processPath;
        var fileName = Path.GetFileNameWithoutExtension(exe);

        if (string.Equals(fileName, "dotnet", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(entryDllPath))
        {
            return $"\"{exe}\" \"{entryDllPath}\" {MinimizedArgument}";
        }

        return $"\"{exe}\" {MinimizedArgument}";
    }
}
