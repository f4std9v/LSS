using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace LanShareSharp.Models;

/// <summary>
/// 一个共享配置：一个端口绑定一个根目录。运行时状态不参与序列化。
/// </summary>
public sealed class ShareConfig : INotifyPropertyChanged, IDataErrorInfo
{
    private string _name = "新共享";
    private int _port = 8080;
    private string _rootPath = string.Empty;
    private bool _allowWrite = true;
    private bool _enabled = true;

    private bool _isRunning;
    private string? _lastError;
    private string? _runningSignature;
    private int _runningPort;
    private string? _localUrl;
    private string? _primaryUrl;
    private string? _urlsText;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name
    {
        get => _name;
        set
        {
            value ??= string.Empty;
            if (_name == value) return;
            _name = value;
            OnPropertyChanged();
            NotifyConfigChanged();
        }
    }

    public int Port
    {
        get => _port;
        set
        {
            if (_port == value) return;
            _port = value;
            OnPropertyChanged();
            NotifyConfigChanged();
        }
    }

    public string RootPath
    {
        get => _rootPath;
        set
        {
            value ??= string.Empty;
            if (_rootPath == value) return;
            _rootPath = value;
            OnPropertyChanged();
            NotifyConfigChanged();
        }
    }

    public bool AllowWrite
    {
        get => _allowWrite;
        set
        {
            if (_allowWrite == value) return;
            _allowWrite = value;
            OnPropertyChanged();
            NotifyConfigChanged();
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            OnPropertyChanged();
            NotifyConfigChanged();
        }
    }

    [JsonIgnore]
    public bool IsRunning => _isRunning;

    [JsonIgnore]
    public string? LastError => _lastError;

    [JsonIgnore]
    public string? RunningSignature => _runningSignature;

    [JsonIgnore]
    public int RunningPort => _runningPort;

    [JsonIgnore]
    public string LocalUrl => _localUrl ?? string.Empty;

    [JsonIgnore]
    public string PrimaryUrl => _primaryUrl ?? string.Empty;

    [JsonIgnore]
    public string UrlsText => _urlsText ?? string.Empty;

    /// <summary>用于判断运行中的服务是否落后于当前编辑内容（名称、端口、目录、写入权限）。</summary>
    [JsonIgnore]
    public string ConfigSignature => $"{Name}\u001f{Port}\u001f{RootPath}\u001f{AllowWrite}";

    [JsonIgnore]
    public bool HasPendingChanges => _isRunning && !string.Equals(_runningSignature, ConfigSignature, StringComparison.Ordinal);

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "未命名共享" : Name.Trim();

    [JsonIgnore]
    public string PortLabel => $"端口 {Port}";

    [JsonIgnore]
    public string FolderName
    {
        get
        {
            if (string.IsNullOrWhiteSpace(RootPath)) return "未设置目录";
            var trimmed = RootPath.TrimEnd('\\', '/');
            var name = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? trimmed : name;
        }
    }

    [JsonIgnore]
    public string PortAndFolder => $"{PortLabel} · {FolderName}";

    [JsonIgnore]
    public string StatusText
    {
        get
        {
            if (_isRunning) return HasPendingChanges ? "运行中 · 待应用" : "运行中";
            return string.IsNullOrEmpty(_lastError) ? "已停止" : "启动失败";
        }
    }

    [JsonIgnore]
    public string StatusColor
    {
        get
        {
            if (_isRunning) return HasPendingChanges ? "#FBBF24" : "#34D399";
            return string.IsNullOrEmpty(_lastError) ? "#64748B" : "#F87171";
        }
    }

    [JsonIgnore]
    public string SubtitleText
    {
        get
        {
            if (_isRunning)
                return HasPendingChanges ? "配置已修改，保存并应用后生效" : PrimaryUrl;
            if (!string.IsNullOrEmpty(_lastError)) return _lastError!;
            return _enabled ? "未启动 · 应用启动时自动加载" : "未启动 · 不随应用自动启动";
        }
    }

    public void MarkRunning(string signature, int runningPort, string localUrl, string primaryUrl, string urlsText)
    {
        _runningSignature = signature;
        _runningPort = runningPort;
        _localUrl = localUrl;
        _primaryUrl = primaryUrl;
        _urlsText = urlsText;
        _isRunning = true;
        _lastError = null;
        NotifyRuntimeChanged();
    }

    public void MarkStopped(string? error = null)
    {
        _isRunning = false;
        _runningSignature = null;
        _runningPort = 0;
        _localUrl = null;
        _primaryUrl = null;
        _urlsText = null;
        _lastError = error;
        NotifyRuntimeChanged();
    }

    public ShareConfig Clone() => new()
    {
        Id = Id,
        Name = Name,
        Port = Port,
        RootPath = RootPath,
        AllowWrite = AllowWrite,
        Enabled = Enabled
    };

    /// <summary>返回 null 表示配置有效，否则返回中文错误信息。</summary>
    public string? Validate()
    {
        return this[nameof(Name)] ?? this[nameof(Port)] ?? this[nameof(RootPath)];
    }

    [JsonIgnore]
    public string Error => string.Empty;

    public string? this[string columnName] => columnName switch
    {
        nameof(Name) => string.IsNullOrWhiteSpace(Name) ? "请输入共享名称" : null,
        nameof(Port) => Port is < 1 or > 65535 ? "端口必须在 1–65535 之间" : null,
        nameof(RootPath) => string.IsNullOrWhiteSpace(RootPath)
            ? "请选择共享目录"
            : (!Directory.Exists(RootPath) ? "目录不存在，请重新选择" : null),
        _ => null
    };

    // IDataErrorInfo 的接口签名不可空；对 WPF 绑定返回空字符串表示“无错误”
    string IDataErrorInfo.this[string columnName] => this[columnName] ?? string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void NotifyConfigChanged()
    {
        OnPropertyChanged(nameof(ConfigSignature));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(PortLabel));
        OnPropertyChanged(nameof(FolderName));
        OnPropertyChanged(nameof(PortAndFolder));
        OnPropertyChanged(nameof(HasPendingChanges));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusColor));
        OnPropertyChanged(nameof(SubtitleText));
    }

    private void NotifyRuntimeChanged()
    {
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(LastError));
        OnPropertyChanged(nameof(RunningSignature));
        OnPropertyChanged(nameof(RunningPort));
        OnPropertyChanged(nameof(LocalUrl));
        OnPropertyChanged(nameof(PrimaryUrl));
        OnPropertyChanged(nameof(UrlsText));
        OnPropertyChanged(nameof(HasPendingChanges));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusColor));
        OnPropertyChanged(nameof(SubtitleText));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
