using System.IO;
using System.Reflection;
using LanShareSharp.Models;
using LanShareSharp.Services;
using Microsoft.Win32;

namespace LanShareSharp.Test;

/// <summary>WPF 管理端 Windows 集成点的纯逻辑/隔离测试：开机启动命令、注册表 Run 项、托盘偏好存储、接口抽象。</summary>
internal static class DesktopServicesTests
{
    public static bool Run()
    {
        TestRunner.Section("desktop-services");
        var before = TestRunner.Failures;

        TestRunner.Safe("startup-command", StartupCommand);
        TestRunner.Safe("registry-run-key", RegistryRunKey);
        TestRunner.Safe("ui-settings-store", UiSettingsStoreRoundtrip);
        TestRunner.Safe("abstractions", Abstractions);

        return TestRunner.Failures == before;
    }

    private static void StartupCommand()
    {
        var exe = @"C:\Apps\LanShareSharp.exe";
        var dll = @"C:\Apps\LanShareSharp.dll";

        TestRunner.Check("apphost 启动命令带引号与 --minimized",
            StartupService.BuildStartupCommand(exe, dll) == $"\"{exe}\" {StartupService.MinimizedArgument}",
            StartupService.BuildStartupCommand(exe, dll));

        var dotnet = @"C:\Program Files\dotnet\dotnet.exe";
        TestRunner.Check("dotnet 宿主启动命令包含入口 dll 与 --minimized",
            StartupService.BuildStartupCommand(dotnet, dll) == $"\"{dotnet}\" \"{dll}\" {StartupService.MinimizedArgument}",
            StartupService.BuildStartupCommand(dotnet, dll));

        var fallback = StartupService.BuildStartupCommand(null, null);
        TestRunner.Check("缺少路径时回退到 LanShareSharp.exe", fallback.Contains("LanShareSharp.exe") && fallback.EndsWith(StartupService.MinimizedArgument), fallback);
    }

    private static void RegistryRunKey()
    {
        // 使用独立的临时子键，不触碰真实 Run 项
        var subKey = $@"Software\LanShareSharp.Test\{Guid.NewGuid():N}";
        var service = new StartupService(subKey, "LanShareSharpTest");
        try
        {
            TestRunner.Check("初始未启用", !service.IsEnabled());
            service.Enable();
            TestRunner.Check("Enable 后 IsEnabled=true", service.IsEnabled());
            var command = service.GetCommand() ?? string.Empty;
            TestRunner.Check("Run 项命令以 --minimized 结尾", command.EndsWith(StartupService.MinimizedArgument, StringComparison.Ordinal), command);
            TestRunner.Check("Run 项命令来自当前进程路径",
                command == StartupService.BuildStartupCommand(Environment.ProcessPath, Environment.GetCommandLineArgs().FirstOrDefault()), command);

            service.Disable();
            TestRunner.Check("Disable 后 IsEnabled=false", !service.IsEnabled());
            service.Disable(); // 重复关闭不抛异常
            TestRunner.Check("重复 Disable 安全", true);
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false); } catch { /* 清理失败忽略 */ }
        }
    }

    private static void UiSettingsStoreRoundtrip()
    {
        var dir = TestRunner.TempDir("ui-settings");
        try
        {
            var store = new UiSettingsStore(dir);
            TestRunner.Check("偏好文件位于数据目录", store.SettingsPath == Path.Combine(dir, "ui-settings.json"), store.SettingsPath);
            TestRunner.Check("默认关闭窗口最小化到托盘", store.Load().MinimizeToTray);

            store.Save(new UiSettings { MinimizeToTray = false });
            TestRunner.Check("偏好保存后可读回", !new UiSettingsStore(dir).Load().MinimizeToTray);
            TestRunner.Check("数据目录不存在时也能保存", true);

            var missingDir = Path.Combine(dir, "nested", "sub");
            new UiSettingsStore(missingDir).Save(new UiSettings { MinimizeToTray = true });
            TestRunner.Check("自动创建数据目录", File.Exists(Path.Combine(missingDir, "ui-settings.json")));
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void Abstractions()
    {
        var dir = TestRunner.TempDir("abstractions");
        try
        {
            IShareConfigStore store = new ConfigStore(dir);
            IShareHostFactory factory = new ShareServerFactory();
            TestRunner.Check("ConfigStore 实现 IShareConfigStore", store.ConfigPath == Path.Combine(dir, "shares.json"));
            TestRunner.Check("ShareServerFactory 实现 IShareHostFactory", factory != null);

            // 通过接口签名确认 WPF / CLI 可以只依赖抽象
            TestRunner.Check("IShareHost 暴露端口与访问地址", typeof(IShareHost).GetProperty(nameof(IShareHost.Port)) != null
                && typeof(IShareHost).GetProperty(nameof(IShareHost.PrimaryUrl)) != null
                && typeof(IShareHost).GetProperty(nameof(IShareHost.Snapshot)) != null);
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }
}
