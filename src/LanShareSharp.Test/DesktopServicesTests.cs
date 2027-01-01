using System.IO;
using System.Reflection;
using System.Text;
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
        TestRunner.Safe("app-version", AppVersionFormatting);
        TestRunner.Safe("registry-run-key", RegistryRunKey);
        TestRunner.Safe("ui-settings-store", UiSettingsStoreRoundtrip);
        TestRunner.Safe("dpapi-secret", DpapiSecret);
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

    private static void AppVersionFormatting()
    {
        TestRunner.Check("当前应用版本为 1.1", AppVersion.Current == "1.1", AppVersion.Current);
        TestRunner.Check("版本号省略末尾 .0",
            AppVersion.Format(new Version(1, 1, 0, 0)) == "1.1"
            && AppVersion.Format(new Version(1, 0, 0, 0)) == "1.0"
            && AppVersion.Format(new Version(1, 1, 2, 0)) == "1.1.2"
            && AppVersion.Format(new Version(1, 1, 0, 5)) == "1.1.0.5"
            && AppVersion.Format(null) == "1.0",
            AppVersion.Format(new Version(1, 1, 0, 0)));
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
            var defaults = store.Load();
            TestRunner.Check("默认关闭窗口最小化到托盘", defaults.MinimizeToTray);
            TestRunner.Check("默认 DDNS 主机记录为 lss", defaults.AliyunRecordPrefix == "lss", defaults.AliyunRecordPrefix);

            store.Save(new UiSettings { MinimizeToTray = false });
            TestRunner.Check("偏好保存后可读回", !new UiSettingsStore(dir).Load().MinimizeToTray);
            TestRunner.Check("数据目录不存在时也能保存", true);

            var withAliyun = new UiSettings
            {
                MinimizeToTray = true,
                AliyunAccessKeyId = "LTAI-test-id",
                AliyunAccessKeySecretProtected = SecretProtector.Protect("test-secret-value"),
                AliyunDomain = "doer.ltd",
                AliyunRecordPrefix = "download",
                AliyunUseLanIp = true,
                AliyunLanIp = "192.168.1.50",
                AliyunAutoSync = true,
                AliyunLastSyncedIp = "203.0.113.8",
                AliyunLastSyncedAtUtc = "2027-01-01T12:00:00+08:00"
            };
            store.Save(withAliyun);
            var reloaded = new UiSettingsStore(dir).Load();
            TestRunner.Check("阿里云 DDNS 偏好字段完整往返",
                reloaded.AliyunAccessKeyId == "LTAI-test-id"
                && reloaded.AliyunDomain == "doer.ltd"
                && reloaded.AliyunRecordPrefix == "download"
                && reloaded.AliyunUseLanIp
                && reloaded.AliyunLanIp == "192.168.1.50"
                && reloaded.AliyunAutoSync
                && reloaded.AliyunLastSyncedIp == "203.0.113.8"
                && reloaded.AliyunLastSyncedAtUtc == "2027-01-01T12:00:00+08:00"
                && SecretProtector.Unprotect(reloaded.AliyunAccessKeySecretProtected) == "test-secret-value");
            TestRunner.Check("ui-settings.json 不保存 AccessKey Secret 明文",
                !File.ReadAllText(store.SettingsPath).Contains("test-secret-value", StringComparison.Ordinal));

            var missingDir = Path.Combine(dir, "nested", "sub");
            new UiSettingsStore(missingDir).Save(new UiSettings { MinimizeToTray = true });
            TestRunner.Check("自动创建数据目录", File.Exists(Path.Combine(missingDir, "ui-settings.json")));
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void DpapiSecret()
    {
        const string secret = "LTAI-test-secret-中文-!@#";
        var encrypted = SecretProtector.Protect(secret);

        TestRunner.Check("DPAPI 加密结果非空且不等于明文", encrypted.Length > 20 && encrypted != secret);
        TestRunner.Check("DPAPI 加密结果不含明文片段", !encrypted.Contains("LTAI", StringComparison.Ordinal) && !encrypted.Contains("中文", StringComparison.Ordinal));
        TestRunner.Check("DPAPI 可解密还原", SecretProtector.Unprotect(encrypted) == secret, SecretProtector.Unprotect(encrypted));
        TestRunner.Check("DPAPI 空值处理", SecretProtector.Protect("") == "" && SecretProtector.Unprotect("") == "");
        TestRunner.Check("DPAPI 非法密文安全返回空字符串",
            SecretProtector.Unprotect("not-base64!!!") == ""
            && SecretProtector.Unprotect(Convert.ToBase64String(Encoding.UTF8.GetBytes("garbage"))) == "");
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
