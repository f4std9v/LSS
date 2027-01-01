using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using LanShareSharp.Models;
using LanShareSharp.Services;

namespace LanShareSharp.Cli;

/// <summary>
/// 跨平台命令行宿主：按 JSON 配置启动共享（Windows / Linux / 树莓派均可运行）。
/// 用法：LanShareSharp.Cli --config /path/to/shares.json
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* 某些重定向终端不支持 */ }

        string? configPath = null;
        var checkOnly = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "-h":
                case "--help":
                    PrintHelp();
                    return 0;

                case "-V":
                case "--version":
                    Console.WriteLine($"LanShareSharp.Cli {GetVersion()}");
                    return 0;

                case "--check":
                    checkOnly = true;
                    break;

                case "-c":
                case "--config":
                    if (i + 1 >= args.Length)
                    {
                        Console.Error.WriteLine("错误：--config 需要一个 JSON 配置文件路径。");
                        return 2;
                    }
                    configPath = args[++i];
                    break;

                default:
                    if (arg.StartsWith('-'))
                    {
                        Console.Error.WriteLine($"错误：未知选项 {arg}。使用 --help 查看用法。");
                        return 2;
                    }
                    if (configPath != null)
                    {
                        Console.Error.WriteLine("错误：只能指定一个配置文件路径。");
                        return 2;
                    }
                    configPath = arg;
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(configPath))
        {
            configPath = Path.GetFullPath(configPath);
            if (!File.Exists(configPath))
            {
                Console.Error.WriteLine($"错误：配置文件不存在：{configPath}");
                return 1;
            }
        }

        var store = !string.IsNullOrWhiteSpace(configPath)
            ? new ConfigStore(configFilePath: configPath)
            : new ConfigStore();

        IReadOnlyList<ShareConfig> shares;
        try
        {
            shares = store.Load(out var warning);
            if (!string.IsNullOrEmpty(warning)) Console.WriteLine($"[警告] {warning}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"错误：读取配置失败：{ex.Message}");
            return 1;
        }

        Console.WriteLine($"配置文件：{store.ConfigPath}");

        var enabled = shares.Where(s => s.Enabled).ToList();
        var validationErrors = ValidateShares(enabled);

        if (validationErrors.Count > 0)
        {
            Console.Error.WriteLine("配置校验失败：");
            foreach (var error in validationErrors) Console.Error.WriteLine($"  - {error}");
            return 1;
        }

        if (checkOnly)
        {
            Console.WriteLine($"配置检查通过：共 {shares.Count} 个共享，其中 {enabled.Count} 个已启用。");
            return 0;
        }

        if (enabled.Count == 0)
        {
            Console.Error.WriteLine("错误：没有启用（enabled=true）的共享，无服务可启动。");
            return 1;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        PosixSignalRegistration? sigTerm = null;
        if (!OperatingSystem.IsWindows())
        {
            // systemd / docker stop 默认发送 SIGTERM，优雅关闭所有监听端口
            sigTerm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                cts.Cancel();
            });
        }

        IShareHostFactory factory = new ShareServerFactory();
        var started = new List<IShareHost>();
        var failed = 0;

        try
        {
            foreach (var share in enabled)
            {
                if (cts.IsCancellationRequested) break;
                try
                {
                    var host = await factory.StartAsync(share, cts.Token);
                    started.Add(host);
                    Console.WriteLine($"[已启动] {share.DisplayName}  端口 {host.Port}  根目录 {share.RootPath}");
                    Console.WriteLine($"         局域网  {host.PrimaryUrl}");
                    Console.WriteLine($"         本机    {host.LocalUrl}");
                }
                catch (Exception ex)
                {
                    failed++;
                    var message = ex is ShareStartException ? ex.Message : ex.GetBaseException().Message;
                    Console.Error.WriteLine($"[启动失败] {share.DisplayName}：{message}");
                }
            }

            if (started.Count == 0)
            {
                Console.Error.WriteLine("错误：没有成功启动任何共享。");
                return 1;
            }

            Console.WriteLine($"共启动 {started.Count} 个共享。按 Ctrl+C 停止服务。");

            try
            {
                await Task.Delay(Timeout.Infinite, cts.Token);
            }
            catch (OperationCanceledException)
            {
                // 收到 Ctrl+C / SIGTERM
            }
        }
        finally
        {
            if (started.Count > 0) Console.WriteLine("正在停止共享…");
            foreach (var host in started)
            {
                try { await host.DisposeAsync(); } catch { /* 停止阶段忽略单个宿主异常 */ }
            }
            sigTerm?.Dispose();
            if (started.Count > 0) Console.WriteLine("已停止。");
        }

        return failed == 0 ? 0 : 1;
    }

    private static List<string> ValidateShares(IReadOnlyList<ShareConfig> enabled)
    {
        var errors = new List<string>();
        var ports = new Dictionary<int, string>();

        foreach (var share in enabled)
        {
            var error = share.Validate();
            if (error != null)
            {
                errors.Add($"「{share.DisplayName}」：{error}");
                continue;
            }

            if (ports.TryGetValue(share.Port, out var owner))
                errors.Add($"端口 {share.Port} 被「{owner}」和「{share.DisplayName}」重复使用");
            else
                ports[share.Port] = share.DisplayName;
        }

        return errors;
    }

    private static string GetVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version != null ? $"{version.Major}.{version.Minor}.{version.Build}" : "1.0.0";
    }

    private static void PrintHelp()
    {
        Console.WriteLine($"""
            LanShareSharp.Cli {GetVersion()} — 跨平台局域网文件共享命令行宿主

            用法：
              LanShareSharp.Cli --config <shares.json> [--check]
              LanShareSharp.Cli <shares.json> [--check]
              LanShareSharp.Cli [--check]

            选项：
              -c, --config <file>   指定 JSON 配置文件（格式与 WPF 版 shares.json 相同）
                  --check           只校验配置（字段、目录、端口重复），不启动服务
              -h, --help            显示帮助
              -V, --version         显示版本

            说明：
              • 未指定 --config 时使用默认配置目录（Windows: %AppData%\LanShareSharp\shares.json，
                Linux: ~/.config/LanShareSharp/shares.json 或 LSS_DATA_DIR）。
              • 仅启动配置中 enabled=true 的共享；Ctrl+C 或 SIGTERM 会优雅停止全部共享。
              • 树莓派（linux-arm64）发布示例：
                dotnet publish src/LanShareSharp.Cli -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -o publish/cli-linux-arm64
            """);
    }
}
