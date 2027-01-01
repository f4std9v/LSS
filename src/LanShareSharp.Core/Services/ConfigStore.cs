using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using LanShareSharp.Models;

namespace LanShareSharp.Services;

/// <summary>共享配置的 JSON 持久化（默认位于 %AppData%\LanShareSharp\shares.json，Linux 下为 ~/.config/LanShareSharp/shares.json）。</summary>
public sealed class ConfigStore : IShareConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string DataDirectory { get; }
    public string ConfigPath { get; }

    /// <param name="dataDirectory">配置目录；为空时依次使用 LSS_DATA_DIR、系统应用数据目录。</param>
    /// <param name="configFilePath">直接指定 JSON 配置文件路径（CLI 使用），优先级最高。</param>
    public ConfigStore(string? dataDirectory = null, string? configFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(configFilePath))
        {
            ConfigPath = Path.GetFullPath(configFilePath);
            DataDirectory = Path.GetDirectoryName(ConfigPath) ?? Directory.GetCurrentDirectory();
            return;
        }

        var env = Environment.GetEnvironmentVariable("LSS_DATA_DIR");
        DataDirectory = !string.IsNullOrWhiteSpace(dataDirectory)
            ? Path.GetFullPath(dataDirectory)
            : !string.IsNullOrWhiteSpace(env)
                ? Path.GetFullPath(env)
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LanShareSharp");
        ConfigPath = Path.Combine(DataDirectory, "shares.json");
    }

    public IReadOnlyList<ShareConfig> Load(out string? warning)
    {
        warning = null;

        if (!File.Exists(ConfigPath))
        {
            var seeded = CreateDefaultShares();
            TrySave(seeded);
            return seeded;
        }

        try
        {
            var json = File.ReadAllText(ConfigPath, Encoding.UTF8);
            var shares = JsonSerializer.Deserialize<List<ShareConfig>>(json, JsonOptions);
            if (shares == null)
            {
                warning = "配置文件内容为空，已载入默认共享配置";
                var defaults = CreateDefaultShares();
                TrySave(defaults);
                return defaults;
            }

            NormalizeIds(shares);
            return shares;
        }
        catch (Exception ex)
        {
            warning = $"配置文件读取失败，已备份并恢复默认配置：{ex.Message}";
            try
            {
                var backup = Path.Combine(DataDirectory, $"shares.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                File.Copy(ConfigPath, backup, overwrite: true);
            }
            catch
            {
                // 备份失败不影响恢复默认配置
            }

            var defaults = CreateDefaultShares();
            TrySave(defaults);
            return defaults;
        }
    }

    public void Save(IEnumerable<ShareConfig> shares)
    {
        Directory.CreateDirectory(DataDirectory);
        var json = JsonSerializer.Serialize(shares.ToList(), JsonOptions);
        var tempPath = ConfigPath + ".tmp";
        File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, ConfigPath, overwrite: true);
    }

    private bool TrySave(List<ShareConfig> shares)
    {
        try
        {
            Save(shares);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void NormalizeIds(List<ShareConfig> shares)
    {
        var seen = new HashSet<Guid>();
        foreach (var share in shares)
        {
            if (share.Id == Guid.Empty || !seen.Add(share.Id))
            {
                share.Id = Guid.NewGuid();
                seen.Add(share.Id);
            }
        }
    }

    private List<ShareConfig> CreateDefaultShares()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloads = Path.Combine(userProfile, "Downloads");
        var root = Directory.Exists(downloads) ? downloads : userProfile;
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) root = AppContext.BaseDirectory;

        return new List<ShareConfig>
        {
            new()
            {
                Name = "我的共享",
                Port = NetworkHelper.FindFreePort(8080),
                RootPath = root,
                AllowWrite = true,
                Enabled = true
            }
        };
    }
}
