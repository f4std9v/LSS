using System.IO;
using System.Text;
using System.Text.Json;

namespace LanShareSharp.Services;

/// <summary>WPF 管理端的界面偏好（不参与共享配置的序列化）。</summary>
public sealed class UiSettings
{
    /// <summary>点击窗口关闭按钮时隐藏到托盘，共享服务继续运行。</summary>
    public bool MinimizeToTray { get; set; } = true;

    // ---------- 阿里云 DDNS（AccessKey Secret 只保存 DPAPI 加密后的 Base64） ----------
    public string AliyunAccessKeyId { get; set; } = string.Empty;
    public string AliyunAccessKeySecretProtected { get; set; } = string.Empty;
    public string AliyunDomain { get; set; } = string.Empty;
    public string AliyunRecordPrefix { get; set; } = "www";
    /// <summary>true 时解析为本机内网 IP；false 时解析为公网 IP（默认）。</summary>
    public bool AliyunUseLanIp { get; set; }
    public string AliyunLanIp { get; set; } = string.Empty;
    public bool AliyunAutoSync { get; set; }
    public string AliyunLastSyncedIp { get; set; } = string.Empty;
    public string AliyunLastSyncedAtUtc { get; set; } = string.Empty;
}

public sealed class UiSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public string SettingsPath { get; }

    public UiSettingsStore(string dataDirectory)
    {
        SettingsPath = Path.Combine(dataDirectory, "ui-settings.json");
    }

    public UiSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new UiSettings();
            var json = File.ReadAllText(SettingsPath, Encoding.UTF8);
            return JsonSerializer.Deserialize<UiSettings>(json, JsonOptions) ?? new UiSettings();
        }
        catch
        {
            return new UiSettings();
        }
    }

    public void Save(UiSettings settings)
    {
        var dir = Path.GetDirectoryName(SettingsPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, JsonOptions), new UTF8Encoding(false));
    }
}
