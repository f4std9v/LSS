using System.ComponentModel;
using System.IO;
using System.Text.Json;
using LanShareSharp.Models;

namespace LanShareSharp.Test;

internal static class ShareConfigTests
{
    public static bool Run()
    {
        TestRunner.Section("share-config");
        var before = TestRunner.Failures;

        TestRunner.Safe("validation", Validation);
        TestRunner.Safe("runtime-state", RuntimeState);
        TestRunner.Safe("clone-and-display", CloneAndDisplay);
        TestRunner.Safe("json-ignores-runtime", JsonIgnoresRuntime);

        return TestRunner.Failures == before;
    }

    private static void Validation()
    {
        var dir = TestRunner.TempDir("cfg");
        try
        {
            var share = new ShareConfig { Name = "共享 A", Port = 8080, RootPath = dir };
            TestRunner.Check("有效配置 Validate 返回 null", share.Validate() == null, share.Validate());

            share.Name = "   ";
            TestRunner.Check("空名称报错", share.Validate() == "请输入共享名称", share.Validate());
            share.Name = "共享 A";

            share.Port = 0;
            TestRunner.Check("端口 0 报错", share.Validate()?.Contains("端口") == true, share.Validate());
            share.Port = 70000;
            TestRunner.Check("端口 70000 报错", share.Validate()?.Contains("端口") == true, share.Validate());
            share.Port = 65535;
            TestRunner.Check("端口 65535 有效", share.Validate() == null, share.Validate());
            share.Port = 8080;

            share.RootPath = Path.Combine(dir, "missing");
            TestRunner.Check("目录不存在报错", share.Validate()?.Contains("目录不存在") == true, share.Validate());
            share.RootPath = string.Empty;
            TestRunner.Check("空目录报错", share.Validate() == "请选择共享目录", share.Validate());
            share.RootPath = dir;

            var info = (IDataErrorInfo)share;
            TestRunner.Check("IDataErrorInfo 有效端口返回空字符串", info[nameof(ShareConfig.Port)] == string.Empty);
            share.Port = -1;
            TestRunner.Check("IDataErrorInfo 非法端口返回错误", info[nameof(ShareConfig.Port)].Length > 0);
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void RuntimeState()
    {
        var dir = TestRunner.TempDir("cfg");
        try
        {
            var share = new ShareConfig { Name = "资料", Port = 18080, RootPath = dir, AllowWrite = true, Enabled = true };
            var changes = new List<string?>();
            share.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

            share.MarkRunning(
                share.ConfigSignature,
                18080,
                "http://localhost:18080",
                "http://192.168.1.5:18080",
                "http://192.168.1.5:18080\nhttp://localhost:18080");

            TestRunner.Check("MarkRunning 后 IsRunning=true", share.IsRunning);
            TestRunner.Check("运行中状态文案", share.StatusText == "运行中", share.StatusText);
            TestRunner.Check("运行中状态颜色为绿色", share.StatusColor == "#34D399", share.StatusColor);
            TestRunner.Check("刚启动时无待应用修改", !share.HasPendingChanges);
            TestRunner.Check("运行中副标题显示局域网地址", share.SubtitleText == share.PrimaryUrl, share.SubtitleText);
            TestRunner.Check("运行时属性变更通知包含 IsRunning/StatusText/StatusColor",
                changes.Contains(nameof(ShareConfig.IsRunning))
                && changes.Contains(nameof(ShareConfig.StatusText))
                && changes.Contains(nameof(ShareConfig.StatusColor)));

            share.Name = "资料 2";
            TestRunner.Check("修改名称后出现待应用修改", share.HasPendingChanges);
            TestRunner.Check("待应用状态文案", share.StatusText == "运行中 · 待应用", share.StatusText);
            TestRunner.Check("待应用状态颜色为琥珀色", share.StatusColor == "#FBBF24", share.StatusColor);
            TestRunner.Check("待应用副标题提示保存", share.SubtitleText == "配置已修改，保存并应用后生效", share.SubtitleText);
            TestRunner.Check("配置变更通知包含 HasPendingChanges", changes.Contains(nameof(ShareConfig.HasPendingChanges)));

            share.MarkRunning(
                share.ConfigSignature,
                18080,
                "http://localhost:18080",
                "http://192.168.1.5:18080",
                "http://192.168.1.5:18080\nhttp://localhost:18080");
            TestRunner.Check("重新应用签名后不再待应用", !share.HasPendingChanges);

            share.MarkStopped("端口 18080 已被占用");
            TestRunner.Check("MarkStopped(error) 后 IsRunning=false", !share.IsRunning);
            TestRunner.Check("启动失败状态文案", share.StatusText == "启动失败", share.StatusText);
            TestRunner.Check("启动失败状态颜色为红色", share.StatusColor == "#F87171", share.StatusColor);
            TestRunner.Check("启动失败副标题显示错误", share.SubtitleText == "端口 18080 已被占用", share.SubtitleText);
            TestRunner.Check("停止后清空地址", share.LocalUrl.Length == 0 && share.PrimaryUrl.Length == 0 && share.RunningPort == 0);

            share.MarkStopped();
            TestRunner.Check("普通停止状态文案", share.StatusText == "已停止", share.StatusText);
            TestRunner.Check("启用状态提示自动加载", share.SubtitleText.Contains("自动加载"), share.SubtitleText);
            share.Enabled = false;
            TestRunner.Check("禁用状态提示不自动启动", share.SubtitleText.Contains("不随应用自动启动"), share.SubtitleText);
        }
        finally
        {
            TestRunner.Cleanup(dir);
        }
    }

    private static void CloneAndDisplay()
    {
        var share = new ShareConfig
        {
            Name = "设计资料",
            Port = 18080,
            RootPath = @"C:\Share\Photos\",
            AllowWrite = false,
            Enabled = false
        };

        TestRunner.Check("FolderName 取目录末级", share.FolderName == "Photos", share.FolderName);
        TestRunner.Check("PortAndFolder 组合", share.PortAndFolder == "端口 18080 · Photos", share.PortAndFolder);
        share.RootPath = string.Empty;
        TestRunner.Check("空目录显示未设置", share.FolderName == "未设置目录", share.FolderName);
        share.RootPath = @"C:\";
        TestRunner.Check("盘符根目录显示", share.FolderName == "C:", share.FolderName);
        share.Name = "  ";
        TestRunner.Check("空名称回退为未命名共享", share.DisplayName == "未命名共享", share.DisplayName);

        share.Name = "设计资料";
        share.MarkStopped("错误");
        var clone = share.Clone();
        TestRunner.Check("Clone 复制配置字段",
            clone.Name == share.Name && clone.Port == share.Port && clone.RootPath == share.RootPath
            && clone.AllowWrite == share.AllowWrite && clone.Enabled == share.Enabled && clone.Id == share.Id);
        TestRunner.Check("Clone 是独立对象", !ReferenceEquals(clone, share));
        TestRunner.Check("Clone 不复制运行时错误", !clone.IsRunning && clone.LastError == null && clone.LocalUrl.Length == 0);
    }

    private static void JsonIgnoresRuntime()
    {
        var share = new ShareConfig { Name = "资料", Port = 18080, RootPath = @"D:\Share" };
        share.MarkRunning(share.ConfigSignature, 18080, "http://localhost:18080", "http://192.168.1.5:18080", "all");

        var json = JsonSerializer.Serialize(share, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        TestRunner.Check("序列化包含配置字段",
            root.GetProperty("name").GetString() == "资料"
            && root.GetProperty("port").GetInt32() == 18080
            && root.GetProperty("allowWrite").GetBoolean(),
            json);
        TestRunner.Check("序列化不包含运行时字段",
            !json.Contains("isRunning", StringComparison.OrdinalIgnoreCase)
            && !json.Contains("runningSignature", StringComparison.OrdinalIgnoreCase)
            && !json.Contains("primaryUrl", StringComparison.OrdinalIgnoreCase)
            && !json.Contains("lastError", StringComparison.OrdinalIgnoreCase),
            json);
    }
}
