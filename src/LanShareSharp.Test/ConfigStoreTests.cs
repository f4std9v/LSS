using System.IO;
using System.Text.Json;
using LanShareSharp.Models;
using LanShareSharp.Services;

namespace LanShareSharp.Test;

internal static class ConfigStoreTests
{
    public static bool Run()
    {
        TestRunner.Section("config-store");
        var before = TestRunner.Failures;

        TestRunner.Safe("first-run-seeds-default", FirstRunSeedsDefault);
        TestRunner.Safe("save-load-roundtrip", SaveLoadRoundtrip);
        TestRunner.Safe("empty-list-persists", EmptyListPersists);
        TestRunner.Safe("duplicate-ids-normalized", DuplicateIdsNormalized);
        TestRunner.Safe("corrupt-file-recovers", CorruptFileRecovers);
        TestRunner.Safe("explicit-config-file", ExplicitConfigFile);

        return TestRunner.Failures == before;
    }

    private static void FirstRunSeedsDefault()
    {
        var dir = TestRunner.TempDir("store");
        try
        {
            var store = new ConfigStore(dir);
            TestRunner.Check("配置路径位于数据目录", store.ConfigPath == Path.Combine(dir, "shares.json"), store.ConfigPath);

            var shares = store.Load(out var warning);
            TestRunner.Check("首次加载无警告", warning == null, warning);
            TestRunner.Check("首次加载生成一个默认共享", shares.Count == 1, shares.Count.ToString());
            TestRunner.Check("默认配置写入磁盘", File.Exists(store.ConfigPath));

            var share = shares[0];
            TestRunner.Check("默认共享可写且自动启动", share.AllowWrite && share.Enabled);
            TestRunner.Check("默认端口在合法范围", share.Port is >= 1024 and <= 65535, share.Port.ToString());
            TestRunner.Check("默认根目录存在", Directory.Exists(share.RootPath), share.RootPath);

            var reloaded = new ConfigStore(dir).Load(out var warning2);
            TestRunner.Check("重启后读取同一配置", warning2 == null && reloaded.Count == 1 && reloaded[0].Id == share.Id && reloaded[0].Port == share.Port);
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void SaveLoadRoundtrip()
    {
        var dir = TestRunner.TempDir("store");
        try
        {
            var store = new ConfigStore(dir);
            var a = new ShareConfig { Id = Guid.NewGuid(), Name = "设计资料", Port = 18080, RootPath = @"D:\Share\Design", AllowWrite = true, Enabled = true };
            var b = new ShareConfig { Id = Guid.NewGuid(), Name = "只读素材", Port = 18081, RootPath = @"D:\Share\Assets", AllowWrite = false, Enabled = false };
            a.MarkRunning(a.ConfigSignature, 18080, "http://localhost:18080", "http://192.168.1.5:18080", "all");
            b.MarkStopped("历史错误");

            store.Save(new[] { a, b });
            var json = File.ReadAllText(store.ConfigPath);

            TestRunner.Check("JSON 使用 camelCase 且中文不转义", json.Contains("\"name\": \"设计资料\"") && json.Contains("\"allowWrite\": true"), json);
            TestRunner.Check("JSON 不写入运行时状态",
                !json.Contains("isRunning", StringComparison.OrdinalIgnoreCase)
                && !json.Contains("runningSignature", StringComparison.OrdinalIgnoreCase)
                && !json.Contains("lastError", StringComparison.OrdinalIgnoreCase));

            var loaded = new ConfigStore(dir).Load(out var warning);
            TestRunner.Check("往返加载无警告", warning == null, warning);
            TestRunner.Check("往返加载数量正确", loaded.Count == 2, loaded.Count.ToString());

            if (loaded.Count == 2)
            {
                TestRunner.Check("字段完整往返",
                    loaded[0].Id == a.Id && loaded[0].Name == a.Name && loaded[0].Port == a.Port
                    && loaded[0].RootPath == a.RootPath && loaded[0].AllowWrite == a.AllowWrite && loaded[0].Enabled == a.Enabled
                    && loaded[1].Name == b.Name && loaded[1].Port == b.Port && !loaded[1].AllowWrite && !loaded[1].Enabled);
                TestRunner.Check("加载后运行时状态为空", !loaded[0].IsRunning && loaded[0].LocalUrl.Length == 0 && loaded[1].LastError == null);
            }
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void EmptyListPersists()
    {
        var dir = TestRunner.TempDir("store");
        try
        {
            var store = new ConfigStore(dir);
            store.Save(Array.Empty<ShareConfig>());
            var loaded = store.Load(out var warning);
            TestRunner.Check("保存空数组后不会被默认配置覆盖", warning == null && loaded.Count == 0, loaded.Count.ToString());
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void DuplicateIdsNormalized()
    {
        var dir = TestRunner.TempDir("store");
        try
        {
            var store = new ConfigStore(dir);
            var id = Guid.NewGuid();
            var shares = new[]
            {
                new ShareConfig { Id = id, Name = "A", Port = 18080, RootPath = dir },
                new ShareConfig { Id = id, Name = "B", Port = 18081, RootPath = dir },
                new ShareConfig { Id = Guid.Empty, Name = "C", Port = 18082, RootPath = dir }
            };
            File.WriteAllText(store.ConfigPath, JsonSerializer.Serialize(shares, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));

            var loaded = store.Load(out var warning);
            TestRunner.Check("重复/空 Id 被修正", warning == null && loaded.Count == 3 && loaded.Select(s => s.Id).Distinct().Count() == 3,
                string.Join(",", loaded.Select(s => s.Id)));
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void ExplicitConfigFile()
    {
        var dir = TestRunner.TempDir("store");
        try
        {
            var customPath = Path.Combine(dir, "configs", "pi-shares.json");
            Directory.CreateDirectory(Path.GetDirectoryName(customPath)!);

            var seed = new[]
            {
                new ShareConfig { Name = "树莓派共享", Port = 18080, RootPath = dir, AllowWrite = false }
            };
            File.WriteAllText(customPath, JsonSerializer.Serialize(seed, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

            IShareConfigStore store = new ConfigStore(configFilePath: customPath);
            TestRunner.Check("指定配置文件时 ConfigPath 使用该文件", store.ConfigPath == Path.GetFullPath(customPath), store.ConfigPath);
            TestRunner.Check("指定配置文件时 DataDirectory 为其所在目录", store.DataDirectory == Path.GetDirectoryName(Path.GetFullPath(customPath)), store.DataDirectory);

            var loaded = store.Load(out var warning);
            TestRunner.Check("从指定 JSON 文件读取共享", warning == null && loaded.Count == 1 && loaded[0].Name == "树莓派共享" && !loaded[0].AllowWrite);

            loaded[0].Port = 18090;
            store.Save(loaded);
            var reloaded = new ConfigStore(configFilePath: customPath).Load(out _);
            TestRunner.Check("写回同一个指定配置文件", reloaded.Count == 1 && reloaded[0].Port == 18090 && File.Exists(customPath));
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void CorruptFileRecovers()
    {
        var dir = TestRunner.TempDir("store");
        try
        {
            var store = new ConfigStore(dir);
            File.WriteAllText(store.ConfigPath, "{ this is not valid json");

            var loaded = store.Load(out var warning);
            TestRunner.Check("损坏配置给出警告", !string.IsNullOrEmpty(warning), warning);
            TestRunner.Check("损坏配置回退默认共享", loaded.Count == 1, loaded.Count.ToString());
            TestRunner.Check("损坏文件已备份", Directory.GetFiles(dir, "shares.corrupt-*.json").Length >= 1);

            var reloaded = new ConfigStore(dir).Load(out var warning2);
            TestRunner.Check("恢复后下次启动正常", warning2 == null && reloaded.Count == 1);
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }
}
