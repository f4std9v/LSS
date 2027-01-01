using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LanShareSharp.Models;
using LanShareSharp.Services;
using Microsoft.Win32;

namespace LanShareSharp.Views;

public partial class MainWindow : Window
{
    private const int WM_NCHITTEST = 0x0084;
    private const int HTCLIENT = 1;

    private static readonly HashSet<string> ConfigPropertyNames = new(StringComparer.Ordinal)
    {
        nameof(ShareConfig.Name),
        nameof(ShareConfig.Port),
        nameof(ShareConfig.RootPath),
        nameof(ShareConfig.AllowWrite),
        nameof(ShareConfig.Enabled)
    };

    private readonly IShareConfigStore _store;
    private readonly IShareHostFactory _hostFactory;
    private readonly StartupService _startupService;
    private readonly UiSettingsStore _uiSettingsStore;
    private readonly UiSettings _uiSettings;
    private readonly bool _autoStart;
    private readonly ObservableCollection<ShareConfig> _shares = new();
    private readonly Dictionary<Guid, IShareHost> _servers = new();
    private readonly DispatcherTimer _autoSaveTimer;
    private readonly DispatcherTimer _aliyunSaveTimer;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly PublicIpService _publicIpService = new();

    private TrayIcon? _trayIcon;
    private ShareConfig? _selected;
    private bool _initialized;
    private bool _closing;
    private bool _allowClose;
    private bool _suppressAutoSave;
    private bool _exitRequested;
    private bool _minimizeToTray;
    private bool _loadingPreferences;
    private readonly bool _startMinimized;
    private CancellationTokenSource? _aliyunAutoSyncCts;
    private List<AliyunDnsRecord> _aliyunRecords = new();
    private bool _aliyunBusy;

    /// <summary>XAML / 正常运行使用的无参构造。</summary>
    public MainWindow() : this(null, null, autoStart: true)
    {
    }

    /// <summary>测试可注入临时配置目录，并关闭自动启动。</summary>
    public MainWindow(IShareConfigStore? store, bool autoStart) : this(store, null, autoStart)
    {
    }

    /// <summary>可注入配置存储与共享宿主工厂（便于测试或替换为其他宿主实现）。</summary>
    public MainWindow(IShareConfigStore? store, IShareHostFactory? hostFactory, bool autoStart)
    {
        _store = store ?? new ConfigStore();
        _hostFactory = hostFactory ?? new ShareServerFactory();
        _autoStart = autoStart;
        _startupService = new StartupService();
        _uiSettingsStore = new UiSettingsStore(_store.DataDirectory);
        _uiSettings = _uiSettingsStore.Load();
        _minimizeToTray = _uiSettings.MinimizeToTray;
        _startMinimized = Environment.GetCommandLineArgs()
            .Any(a => string.Equals(a, StartupService.MinimizedArgument, StringComparison.OrdinalIgnoreCase));

        _aliyunSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        InitializeComponent();
        ShareList.ItemsSource = _shares;
        DataDirectoryText.Text = _store.DataDirectory;
        ConfigFilePathText.Text = _store.ConfigPath;

        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _autoSaveTimer.Tick += (_, _) =>
        {
            _autoSaveTimer.Stop();
            AutoSaveNow();
        };

        _aliyunSaveTimer.Tick += (_, _) =>
        {
            _aliyunSaveTimer.Stop();
            if (!_autoStart || _loadingPreferences) return;
            SaveAliyunSettingsFromUi();
            RestartAliyunAutoSync(immediate: true);
        };

        UpdateAliyunTargetText();
    }

    /// <summary>
    /// WindowStyle=None + WindowChrome 时标题栏区域默认被系统当作 HTCAPTION，
    /// 这里在鼠标位于自定义窗口按钮上时返回 HTCLIENT，让 WPF 能收到点击。
    /// </summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_NCHITTEST) return IntPtr.Zero;

        var panel = TitleBarControl.ButtonsPanel;
        if (panel.IsVisible && panel.ActualWidth > 0)
        {
            var screenX = unchecked((short)(lParam.ToInt64() & 0xFFFF));
            var screenY = unchecked((short)((lParam.ToInt64() >> 16) & 0xFFFF));
            var point = PointFromScreen(new Point(screenX, screenY));
            var bounds = panel.TransformToAncestor(this).TransformBounds(
                new Rect(0, 0, panel.ActualWidth, panel.ActualHeight));

            if (bounds.Contains(point))
            {
                handled = true;
                return new IntPtr(HTCLIENT);
            }
        }

        return IntPtr.Zero;
    }

    // ---------- 启动与关闭 ----------

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_initialized) return;
        _initialized = true;

        string? warning;
        IReadOnlyList<ShareConfig> loaded;
        try
        {
            loaded = _store.Load(out warning);
        }
        catch (Exception ex)
        {
            loaded = new List<ShareConfig>();
            warning = $"读取配置失败：{ex.Message}";
        }

        _suppressAutoSave = true;
        try
        {
            foreach (var share in loaded) AttachShare(share);
            if (_shares.Count > 0) ShareList.SelectedIndex = 0;
        }
        finally
        {
            _suppressAutoSave = false;
        }

        UpdateSummary();
        UpdateActionState();

        if (!_autoStart)
        {
            SetStatus("就绪", false);
            return;
        }

        InitializeDesktopIntegration();

        await RunLifecycleAsync(async () =>
        {
            await StartEnabledSharesAsync();
            if (!string.IsNullOrEmpty(warning)) SetStatus(warning, true);
        });

        // 由开机自启动（--minimized）拉起时，启动完共享后隐藏到托盘
        if (_uiSettings.AliyunAutoSync) RestartAliyunAutoSync(immediate: true);
        if (_startMinimized && _trayIcon != null) HideToTray(showBalloon: true);
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;

        // 开启“关闭窗口时最小化到托盘”后，关闭按钮只隐藏窗口，共享服务继续运行；
        // 托盘菜单“退出 LanShareSharp”会设置 _exitRequested 并真正走停止流程。
        if (!_exitRequested && _minimizeToTray && _trayIcon != null)
        {
            e.Cancel = true;
            HideToTray(showBalloon: true);
            return;
        }

        e.Cancel = true;
        if (_closing) return;

        _closing = true;
        _autoSaveTimer.Stop();
        _aliyunSaveTimer.Stop();
        CancelAliyunAutoSync();
        try { if (_autoStart) SaveAliyunSettingsFromUi(); } catch { /* 关闭阶段忽略 */ }

        try
        {
            await _lifecycleGate.WaitAsync();
            try
            {
                var running = _shares.Where(s => s.IsRunning || _servers.ContainsKey(s.Id)).ToList();
                foreach (var share in running)
                {
                    if (_servers.TryGetValue(share.Id, out var server))
                    {
                        _servers.Remove(share.Id);
                        try { await server.DisposeAsync(); } catch { /* 关闭阶段忽略 */ }
                    }
                    share.MarkStopped();
                }

                if (_shares.All(s => s.Validate() == null))
                {
                    try { _store.Save(_shares); } catch { /* 关闭阶段忽略保存失败 */ }
                }
            }
            finally
            {
                _lifecycleGate.Release();
            }
        }
        finally
        {
            _trayIcon?.Dispose();
            _trayIcon = null;
            _allowClose = true;
            Close();
        }
    }

    // ---------- 托盘、开机启动与偏好设置 ----------

    private void InitializeDesktopIntegration()
    {
        _loadingPreferences = true;
        try
        {
            StartWithWindowsCheckBox.IsChecked = _startupService.IsEnabled();
            MinimizeToTrayCheckBox.IsChecked = _minimizeToTray;
            DataDirectoryText.Text = _store.DataDirectory;
            ConfigFilePathText.Text = _store.ConfigPath;

            AliyunAccessKeyIdBox.Text = _uiSettings.AliyunAccessKeyId ?? string.Empty;
            AliyunAccessKeySecretBox.Password = SecretProtector.Unprotect(_uiSettings.AliyunAccessKeySecretProtected);
            AliyunDomainBox.Text = _uiSettings.AliyunDomain ?? string.Empty;
            AliyunRecordPrefixBox.Text = string.IsNullOrWhiteSpace(_uiSettings.AliyunRecordPrefix) ? "lss" : _uiSettings.AliyunRecordPrefix;
            AliyunAutoSyncCheckBox.IsChecked = _uiSettings.AliyunAutoSync;
            AliyunUseLanIpCheckBox.IsChecked = _uiSettings.AliyunUseLanIp;
            RefreshLanIpList(string.IsNullOrWhiteSpace(_uiSettings.AliyunLanIp) ? null : _uiSettings.AliyunLanIp);
            UpdateAliyunLanIpVisibility();
            AliyunRecordsList.ItemsSource = null;
            AliyunRecordListHint.Visibility = Visibility.Collapsed;
            AliyunRecordsList.Visibility = Visibility.Collapsed;

            if (!string.IsNullOrWhiteSpace(_uiSettings.AliyunLastSyncedIp) && !string.IsNullOrWhiteSpace(_uiSettings.AliyunDomain))
            {
                var rr = NormalizeAliyunPrefix(_uiSettings.AliyunRecordPrefix);
                var fqdn = rr == "@" ? _uiSettings.AliyunDomain.Trim() : $"{rr}.{_uiSettings.AliyunDomain.Trim()}";
                var time = DateTimeOffset.TryParse(_uiSettings.AliyunLastSyncedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
                    ? parsed.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture)
                    : string.Empty;
                SetAliyunStatus($"上次同步：{fqdn} → {_uiSettings.AliyunLastSyncedIp}" + (time.Length > 0 ? $"（{time}）" : string.Empty), false);
            }
            else
            {
                SetAliyunStatus("尚未同步：填写 AccessKey、域名与主机记录后点击“立即同步 IP”。", false);
            }
        }
        finally
        {
            _loadingPreferences = false;
        }

        try
        {
            _trayIcon = new TrayIcon("LanShareSharp");
            _trayIcon.ShowRequested += RestoreFromTray;
            _trayIcon.StartAllRequested += OnTrayStartAll;
            _trayIcon.StopAllRequested += OnTrayStopAll;
            _trayIcon.ExitRequested += ExitFromTray;
            UpdateTrayStatus();
        }
        catch (Exception ex)
        {
            _trayIcon = null;
            SetStatus($"系统托盘初始化失败：{ex.Message}", true);
        }
    }

    private void OnTrayStartAll() => _ = RunLifecycleAsync(StartAllSharesAsync);

    private void OnTrayStopAll() => _ = RunLifecycleAsync(StopAllSharesAsync);

    /// <summary>从托盘/最小化/被其他窗口遮挡状态恢复并激活主窗口（第二个实例双击启动时调用）。</summary>
    public void RestoreFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void HideToTray(bool showBalloon)
    {
        Hide();
        if (showBalloon)
        {
            _trayIcon?.ShowBalloon("LanShareSharp 仍在运行", "共享服务保持开启。左键托盘图标恢复窗口，右键选择“退出”可完全退出。");
        }
    }

    private void ExitFromTray()
    {
        _exitRequested = true;
        Close();
    }

    private void UpdateTrayStatus(int? runningCount = null)
    {
        if (_trayIcon == null) return;
        var running = runningCount ?? _shares.Count(s => s.IsRunning);
        _trayIcon.UpdateStatus(
            $"LanShareSharp · {running}/{_shares.Count} 个共享运行中",
            canStartAll: _shares.Any(s => !s.IsRunning),
            canStopAll: running > 0);
    }

    private void StartWithWindows_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingPreferences || !_autoStart) return;

        var want = StartWithWindowsCheckBox.IsChecked == true;
        try
        {
            _startupService.SetEnabled(want);
            SetStatus(want ? "已开启开机自动启动（登录 Windows 后最小化到托盘）" : "已关闭开机自动启动", false);
        }
        catch (Exception ex)
        {
            _loadingPreferences = true;
            try { StartWithWindowsCheckBox.IsChecked = _startupService.IsEnabled(); }
            finally { _loadingPreferences = false; }
            SetStatus($"设置开机启动失败：{ex.Message}", true);
        }
    }

    private void MinimizeToTray_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingPreferences || !_autoStart) return;

        _minimizeToTray = MinimizeToTrayCheckBox.IsChecked == true;
        _uiSettings.MinimizeToTray = _minimizeToTray;
        try
        {
            _uiSettingsStore.Save(_uiSettings);
            SetStatus(_minimizeToTray
                ? "已开启：关闭窗口时最小化到托盘，共享保持运行"
                : "已关闭：关闭窗口时将停止全部共享并退出", false);
        }
        catch (Exception ex)
        {
            SetStatus($"保存偏好设置失败：{ex.Message}", true);
        }
    }

    private void OpenDataFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_store.DataDirectory);
            Process.Start(new ProcessStartInfo { FileName = _store.DataDirectory, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus($"无法打开配置目录：{ex.Message}", true);
        }
    }

    // ---------- 阿里云域名解析同步（DDNS） ----------

    private void AliyunText_Changed(object sender, TextChangedEventArgs e)
    {
        UpdateAliyunTargetText();
        ScheduleAliyunSave();
    }

    private void AliyunPassword_Changed(object sender, RoutedEventArgs e) => ScheduleAliyunSave();

    private void AliyunUseLanIp_Changed(object sender, RoutedEventArgs e)
    {
        UpdateAliyunLanIpVisibility();
        UpdateAliyunTargetText();
        if (_loadingPreferences || !_autoStart) return;

        // 切换外网/内网后清空上次同步记录，让自动同步重新写入一次
        _uiSettings.AliyunLastSyncedIp = string.Empty;
        _uiSettings.AliyunLastSyncedAtUtc = string.Empty;
        SaveAliyunSettingsFromUi();
        RestartAliyunAutoSync(immediate: true);

        if (_aliyunBusy) return;

        var settings = GetAliyunSettingsFromUi();
        var error = settings.Validate();
        if (error != null)
        {
            SetAliyunStatus("已切换解析地址类型，但配置不完整：" + error, true);
            return;
        }

        if (settings.UseLanIp)
        {
            var hasLanIp = !string.IsNullOrEmpty(settings.LanIp);
            SetAliyunStatus(hasLanIp
                ? $"已切换为内网解析：{settings.LanIp}（仅同一局域网可访问）。点击“立即同步 IP”写入阿里云。"
                : "已切换为内网解析，但未检测到可用的内网 IPv4 地址，请检查网络后点击“重新检测”。", !hasLanIp);
        }
        else
        {
            SetAliyunStatus("已切换为外网解析：自动获取当前公网 IP（保持现状）。点击“立即同步 IP”写入阿里云。", false);
        }
    }

    private void AliyunLanIpList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateAliyunTargetText();
        if (_loadingPreferences || !_autoStart) return;

        _uiSettings.AliyunLanIp = AliyunLanIpList.SelectedItem as string ?? string.Empty;
        _uiSettings.AliyunLastSyncedIp = string.Empty;
        _uiSettings.AliyunLastSyncedAtUtc = string.Empty;
        ScheduleAliyunSave();

        if (AliyunUseLanIpCheckBox.IsChecked == true && !_aliyunBusy)
        {
            var ip = _uiSettings.AliyunLanIp;
            SetAliyunStatus(ip.Length > 0
                ? $"已选择内网 IP：{ip}。点击“立即同步 IP”写入阿里云。"
                : "未选择内网 IP，请检查网络后点击“重新检测”。", ip.Length == 0);
        }
    }

    private void AliyunRefreshLanIpButton_Click(object sender, RoutedEventArgs e)
    {
        var previous = AliyunLanIpList.SelectedItem as string
            ?? (string.IsNullOrWhiteSpace(_uiSettings.AliyunLanIp) ? null : _uiSettings.AliyunLanIp);
        RefreshLanIpList(previous);

        var selected = AliyunLanIpList.SelectedItem as string;
        if (_autoStart && !_loadingPreferences)
        {
            var changed = !string.Equals(_uiSettings.AliyunLanIp, selected ?? string.Empty, StringComparison.Ordinal);
            _uiSettings.AliyunLanIp = selected ?? string.Empty;
            if (changed)
            {
                _uiSettings.AliyunLastSyncedIp = string.Empty;
                _uiSettings.AliyunLastSyncedAtUtc = string.Empty;
            }
            ScheduleAliyunSave();
        }

        if (AliyunUseLanIpCheckBox.IsChecked == true && !_aliyunBusy)
        {
            SetAliyunStatus(selected != null
                ? $"已重新检测本机内网 IP：{selected}"
                : "未检测到可用的内网 IPv4 地址，请检查网络连接。", selected == null);
        }
    }

    private void RefreshLanIpList(string? preferredIp)
    {
        var previousLoading = _loadingPreferences;
        _loadingPreferences = true;
        try
        {
            var addresses = NetworkHelper.GetLanAddresses();
            AliyunLanIpList.ItemsSource = null;
            AliyunLanIpList.ItemsSource = addresses;

            string? selected = null;
            if (!string.IsNullOrWhiteSpace(preferredIp) && addresses.Contains(preferredIp))
                selected = preferredIp;
            else if (addresses.Count > 0)
                selected = addresses[0];

            AliyunLanIpList.SelectedItem = selected;
            AliyunLanIpList.Visibility = addresses.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            AliyunLanIpHint.Text = addresses.Count > 0
                ? $"检测到 {addresses.Count} 个内网 IPv4，点击选择用于解析的地址："
                : "未检测到可用的内网 IPv4 地址，请检查网络连接后点击“重新检测”。";
        }
        finally
        {
            _loadingPreferences = previousLoading;
        }

        UpdateAliyunTargetText();
    }

    private void UpdateAliyunLanIpVisibility()
    {
        AliyunLanIpPanel.Visibility = AliyunUseLanIpCheckBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateAliyunTargetText()
    {
        if (AliyunTargetText == null || AliyunDomainBox == null || AliyunRecordPrefixBox == null) return;

        var rr = NormalizeAliyunPrefix(AliyunRecordPrefixBox.Text);
        var domain = AliyunDomainBox.Text.Trim();
        var fqdn = domain.Length == 0
            ? (rr == "@" ? "你的域名" : $"{rr}.你的域名")
            : (rr == "@" ? domain : $"{rr}.{domain}");

        if (AliyunUseLanIpCheckBox.IsChecked == true)
        {
            var ip = AliyunLanIpList.SelectedItem as string;
            AliyunTargetText.Text = ip == null
                ? $"当前解析目标：内网 IP（未检测到可用地址） → {fqdn}"
                : $"当前解析目标：内网 {ip} → {fqdn}（仅同一局域网可访问）";
        }
        else
        {
            AliyunTargetText.Text = $"当前解析目标：外网 IP（自动获取公网 IPv4） → {fqdn}（保持现状）";
        }
    }

    private void ScheduleAliyunSave()
    {
        if (!_autoStart || _loadingPreferences) return;
        _aliyunSaveTimer.Stop();
        _aliyunSaveTimer.Start();
    }

    private void AliyunAutoSync_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingPreferences || !_autoStart) return;

        _uiSettings.AliyunAutoSync = AliyunAutoSyncCheckBox.IsChecked == true;
        SaveAliyunSettingsFromUi();
        RestartAliyunAutoSync(immediate: true);

        if (_uiSettings.AliyunAutoSync)
        {
            var error = GetAliyunSettingsFromUi().Validate();
            SetAliyunStatus(error != null
                ? "已开启自动同步，但配置不完整：" + error
                : "已开启自动同步，将在几秒后检查目标 IP 并同步到阿里云。", error != null);
        }
        else if (!_aliyunBusy)
        {
            SetAliyunStatus("已关闭自动同步。", false);
        }
    }

    private static string NormalizeAliyunPrefix(string? text)
    {
        var value = (text ?? string.Empty).Trim();
        return value.Length == 0 ? "@" : value;
    }

    private AliyunDnsSettings GetAliyunSettingsFromUi() => new()
    {
        AccessKeyId = AliyunAccessKeyIdBox.Text.Trim(),
        AccessKeySecret = AliyunAccessKeySecretBox.Password,
        DomainName = AliyunDomainBox.Text.Trim(),
        RecordPrefix = NormalizeAliyunPrefix(AliyunRecordPrefixBox.Text),
        UseLanIp = AliyunUseLanIpCheckBox.IsChecked == true,
        LanIp = AliyunLanIpList.SelectedItem as string ?? string.Empty
    };

    private void SaveAliyunSettingsFromUi()
    {
        if (!_autoStart) return;

        _uiSettings.AliyunAccessKeyId = AliyunAccessKeyIdBox.Text.Trim();
        var secret = AliyunAccessKeySecretBox.Password;
        try
        {
            _uiSettings.AliyunAccessKeySecretProtected = string.IsNullOrEmpty(secret)
                ? string.Empty
                : SecretProtector.Protect(secret);
        }
        catch (Exception ex)
        {
            SetAliyunStatus("AccessKey Secret 加密失败：" + ex.Message, true);
            return;
        }

        _uiSettings.AliyunDomain = AliyunDomainBox.Text.Trim();
        _uiSettings.AliyunRecordPrefix = NormalizeAliyunPrefix(AliyunRecordPrefixBox.Text);
        _uiSettings.AliyunUseLanIp = AliyunUseLanIpCheckBox.IsChecked == true;
        _uiSettings.AliyunLanIp = AliyunLanIpList.SelectedItem as string ?? string.Empty;
        _uiSettings.AliyunAutoSync = AliyunAutoSyncCheckBox.IsChecked == true;

        try
        {
            _uiSettingsStore.Save(_uiSettings);
        }
        catch (Exception ex)
        {
            SetAliyunStatus("保存阿里云配置失败：" + ex.Message, true);
        }
    }

    private static AliyunDnsClient CreateAliyunClient(AliyunDnsSettings settings)
        => new(settings.AccessKeyId, settings.AccessKeySecret);

    private void SetAliyunStatus(string message, bool isError)
    {
        AliyunStatusText.Text = message;
        AliyunStatusText.ToolTip = message;
        AliyunStatusText.Foreground = (Brush)FindResource(isError ? "DangerBrush" : "MutedBrush");
    }

    private void SetAliyunBusy(bool busy)
    {
        _aliyunBusy = busy;
        AliyunLoadRecordsButton.IsEnabled = !busy;
        AliyunSyncNowButton.IsEnabled = !busy;
    }

    private async void AliyunLoadRecordsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_aliyunBusy) return;

        var settings = GetAliyunSettingsFromUi();
        var error = settings.Validate();
        if (error != null)
        {
            SetAliyunStatus(error, true);
            return;
        }

        SaveAliyunSettingsFromUi();
        SetAliyunBusy(true);
        SetAliyunStatus($"正在连接阿里云并读取 {settings.DomainName} 的 A 记录…", false);

        try
        {
            using var client = CreateAliyunClient(settings);
            var records = await client.DescribeDomainRecordsAsync(settings.DomainName, "A");
            _aliyunRecords = records.ToList();
            AliyunRecordsList.ItemsSource = null;
            AliyunRecordsList.ItemsSource = _aliyunRecords;

            var hasRecords = _aliyunRecords.Count > 0;
            AliyunRecordListHint.Visibility = hasRecords ? Visibility.Visible : Visibility.Collapsed;
            AliyunRecordsList.Visibility = hasRecords ? Visibility.Visible : Visibility.Collapsed;
            AliyunRecordListHint.Text = $"解析记录（{_aliyunRecords.Count} 条 A 记录，点击可填入主机记录）";

            var matched = _aliyunRecords.FirstOrDefault(r => string.Equals(r.RR, settings.RecordPrefix, StringComparison.OrdinalIgnoreCase));
            if (matched != null) AliyunRecordsList.SelectedItem = matched;

            SetAliyunStatus(
                hasRecords
                    ? $"连接成功：{settings.DomainName} 共有 {_aliyunRecords.Count} 条 A 记录。"
                    : $"连接成功：{settings.DomainName} 暂无 A 记录，点击“立即同步 IP”将新建 {settings.RecordFqdn}。",
                false);
        }
        catch (Exception ex)
        {
            SetAliyunStatus("连接失败：" + ex.Message, true);
        }
        finally
        {
            SetAliyunBusy(false);
        }
    }

    private void AliyunRecordsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingPreferences) return;
        if (AliyunRecordsList.SelectedItem is AliyunDnsRecord record)
        {
            AliyunRecordPrefixBox.Text = record.RR;
            SetAliyunStatus($"已选择主机记录 {record.RR}（当前解析值 {record.Value}）。点击“立即同步 IP”可更新为当前公网 IP。", false);
        }
    }

    private async void AliyunSyncNowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_aliyunBusy) return;

        var settings = GetAliyunSettingsFromUi();
        var error = settings.Validate();
        if (error != null)
        {
            SetAliyunStatus(error, true);
            return;
        }

        SaveAliyunSettingsFromUi();
        SetAliyunBusy(true);
        SetAliyunStatus("正在获取本机公网 IP 并同步到阿里云…", false);

        try
        {
            using var client = CreateAliyunClient(settings);
            var service = new AliyunDnsSyncService(_publicIpService, client);
            var result = await service.SyncAsync(settings, knownIp: null, force: true);
            ApplyAliyunSyncResult(result, fromAuto: false);
        }
        catch (Exception ex)
        {
            SetAliyunStatus("同步失败：" + ex.Message, true);
        }
        finally
        {
            SetAliyunBusy(false);
        }
    }

    private void ApplyAliyunSyncResult(AliyunDnsSyncResult result, bool fromAuto)
    {
        if (fromAuto && result.Skipped) return;

        var prefix = fromAuto ? "自动同步：" : string.Empty;
        string message;

        switch (result.Action)
        {
            case AliyunDnsSyncAction.Created:
                message = $"{prefix}已新建解析 {result.RecordFqdn} → {result.Ip}";
                break;
            case AliyunDnsSyncAction.Updated:
                message = $"{prefix}已更新解析 {result.RecordFqdn} → {result.Ip}（{result.Records.Count} 条 A 记录）";
                break;
            default:
                message = result.Skipped
                    ? $"{prefix}目标 IP 未变化（{result.Ip}），跳过更新"
                    : $"{prefix}解析已是最新：{result.RecordFqdn} → {result.Ip}";
                break;
        }

        SetAliyunStatus(message, false);

        if (result.Skipped) return;

        _uiSettings.AliyunLastSyncedIp = result.Ip;
        _uiSettings.AliyunLastSyncedAtUtc = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture);
        try { _uiSettingsStore.Save(_uiSettings); } catch { /* 下次操作仍会重试保存 */ }
    }

    private void RestartAliyunAutoSync(bool immediate)
    {
        CancelAliyunAutoSync();
        if (!_autoStart || !_uiSettings.AliyunAutoSync) return;

        var settings = GetAliyunSettingsFromUi();
        if (settings.Validate() != null) return;

        var cts = new CancellationTokenSource();
        _aliyunAutoSyncCts = cts;
        _ = RunAliyunAutoSyncLoopAsync(settings, immediate, cts.Token);
    }

    private void CancelAliyunAutoSync()
    {
        var cts = _aliyunAutoSyncCts;
        _aliyunAutoSyncCts = null;
        if (cts == null) return;
        try { cts.Cancel(); } catch { /* ignore */ }
    }

    private async Task RunAliyunAutoSyncLoopAsync(AliyunDnsSettings settings, bool immediate, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(immediate ? 2 : 10), cancellationToken);
            while (!cancellationToken.IsCancellationRequested)
            {
                if (!_aliyunBusy)
                {
                    try
                    {
                        using var client = CreateAliyunClient(settings);
                        var service = new AliyunDnsSyncService(_publicIpService, client);
                        var knownIp = string.IsNullOrWhiteSpace(_uiSettings.AliyunLastSyncedIp) ? null : _uiSettings.AliyunLastSyncedIp;
                        var result = await service.SyncAsync(settings, knownIp, force: false, cancellationToken);
                        ApplyAliyunSyncResult(result, fromAuto: true);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        SetAliyunStatus("自动同步失败：" + ex.Message, true);
                    }
                }

                await Task.Delay(TimeSpan.FromMinutes(5), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // 关闭自动同步或退出应用
        }
    }

    private async Task RunLifecycleAsync(Func<Task> action)
    {
        if (_closing) return;
        if (!await _lifecycleGate.WaitAsync(0)) return;

        try
        {
            await action();
        }
        catch (Exception ex)
        {
            SetStatus($"操作失败：{ex.Message}", true);
        }
        finally
        {
            _lifecycleGate.Release();
            UpdateSummary();
            UpdateActionState();
        }
    }

    // ---------- 共享列表 ----------

    private void AttachShare(ShareConfig share)
    {
        share.PropertyChanged += Share_PropertyChanged;
        _shares.Add(share);
    }

    private void Share_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ShareConfig share) return;

        var isConfig = e.PropertyName != null && ConfigPropertyNames.Contains(e.PropertyName);
        if (isConfig)
        {
            // 停止状态下修改配置时，清除上一次的启动失败提示
            if (!share.IsRunning && share.LastError != null)
            {
                share.MarkStopped(null);
            }

            if (ReferenceEquals(share, _selected)) ClearEditorError();
            if (!_suppressAutoSave && !_closing) ScheduleAutoSave();
        }

        if (ReferenceEquals(share, _selected)) UpdateActionState();
        UpdateSummary();
    }

    private void ShareList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = ShareList.SelectedItem as ShareConfig;
        EditorPanel.DataContext = _selected;
        ClearEditorError();
        UpdateActionState();
    }

    private void UpdateSummary()
    {
        var running = _shares.Count(s => s.IsRunning);
        SummaryText.Text = _shares.Count == 0 ? "尚未创建共享" : $"{running} / {_shares.Count} 个共享运行中";
        ShareCountText.Text = _shares.Count.ToString();
        EmptyListHint.Visibility = _shares.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StartAllButton.IsEnabled = _shares.Any(s => !s.IsRunning);
        StopAllButton.IsEnabled = running > 0;
        UpdateTrayStatus(running);
    }

    private void UpdateActionState()
    {
        var share = _selected;
        var hasSelection = share != null;

        EmptyPanel.Visibility = hasSelection ? Visibility.Collapsed : Visibility.Visible;
        EditorPanel.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;

        if (!hasSelection) return;

        var running = share!.IsRunning;
        var pending = share.HasPendingChanges;

        StartButton.Content = running ? (pending ? "保存并重启" : "重启共享") : "启动共享";
        StopButton.IsEnabled = running;
        OpenBrowserButton.IsEnabled = running;
        CopyButton.IsEnabled = running;
        AddressCard.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        StoppedHint.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---------- 配置持久化 ----------

    private void ScheduleAutoSave()
    {
        _autoSaveTimer.Stop();
        _autoSaveTimer.Start();
    }

    private void AutoSaveNow()
    {
        if (_closing) return;
        if (_shares.Any(s => s.Validate() != null)) return; // 存在无效编辑时暂不写入

        try
        {
            _store.Save(_shares);
        }
        catch (Exception ex)
        {
            SetStatus($"自动保存配置失败：{ex.Message}", true);
        }
    }

    private bool SaveConfig(out string? error)
    {
        error = null;
        try
        {
            _store.Save(_shares);
            return true;
        }
        catch (Exception ex)
        {
            error = $"保存配置失败：{ex.Message}";
            return false;
        }
    }

    // ---------- 校验 ----------

    private string? ValidateForUse(ShareConfig share)
    {
        if (ReferenceEquals(share, _selected) && Validation.GetHasError(PortBox))
            return "端口必须是 1–65535 之间的整数";

        var error = share.Validate();
        if (error != null) return error;

        var other = _shares.FirstOrDefault(s => !ReferenceEquals(s, share) && s.Port == share.Port);
        if (other != null)
            return $"端口 {share.Port} 已被共享「{other.DisplayName}」占用，请更换端口";

        return null;
    }

    private void ShowEditorError(string message)
    {
        EditorError.Text = message;
        EditorError.Visibility = Visibility.Visible;
        SetStatus(message, true);
    }

    private void ClearEditorError()
    {
        if (EditorError.Visibility != Visibility.Visible) return;
        EditorError.Text = string.Empty;
        EditorError.Visibility = Visibility.Collapsed;
    }

    private void EditorField_TextChanged(object sender, TextChangedEventArgs e)
    {
        ClearEditorError();
    }

    // ---------- 启动 / 停止 ----------

    private async Task StartEnabledSharesAsync()
    {
        var targets = _shares.Where(s => s.Enabled).ToList();
        if (targets.Count == 0)
        {
            SetStatus("就绪", false);
            return;
        }

        var started = 0;
        foreach (var share in targets)
        {
            if (await StartShareAsync(share, showStatus: false)) started++;
        }

        var failed = targets.Count - started;
        if (failed == 0)
            SetStatus($"已自动启动 {started} 个共享", false);
        else
            SetStatus($"自动启动完成：{started} 个成功，{failed} 个失败，请查看左侧状态", true);
    }

    private async Task<bool> StartShareAsync(ShareConfig share, bool showStatus = true)
    {
        if (_servers.ContainsKey(share.Id)) return true;

        var error = ValidateForUse(share);
        if (error != null)
        {
            share.MarkStopped(error);
            if (ReferenceEquals(share, _selected)) ShowEditorError(error);
            else SetStatus($"无法启动「{share.DisplayName}」：{error}", true);
            return false;
        }

        try
        {
            var server = await _hostFactory.StartAsync(share);
            _servers[share.Id] = server;
            share.MarkRunning(share.ConfigSignature, server.Port, server.LocalUrl, server.PrimaryUrl, server.UrlsText);

            if (ReferenceEquals(share, _selected)) ClearEditorError();
            if (showStatus) SetStatus($"共享「{share.DisplayName}」已启动：{server.PrimaryUrl}", false);
            return true;
        }
        catch (Exception ex)
        {
            var message = ex is ShareStartException ? ex.Message : $"启动失败：{ex.GetBaseException().Message}";
            share.MarkStopped(message);
            if (ReferenceEquals(share, _selected)) ShowEditorError(message);
            else SetStatus($"无法启动「{share.DisplayName}」：{message}", true);
            return false;
        }
    }

    private async Task StopShareAsync(ShareConfig share, bool showStatus = true)
    {
        if (_servers.TryGetValue(share.Id, out var server))
        {
            _servers.Remove(share.Id);
            await server.DisposeAsync();
        }

        share.MarkStopped();

        if (ReferenceEquals(share, _selected))
        {
            ClearEditorError();
            UpdateActionState();
        }

        if (showStatus) SetStatus($"已停止共享「{share.DisplayName}」", false);
    }

    private async Task<bool> RestartShareAsync(ShareConfig share)
    {
        if (share.IsRunning || _servers.ContainsKey(share.Id))
        {
            await StopShareAsync(share, showStatus: false);
        }

        var ok = await StartShareAsync(share, showStatus: false);
        if (ok) SetStatus($"已应用新配置，共享「{share.DisplayName}」正在运行：{share.PrimaryUrl}", false);
        return ok;
    }

    private async Task SaveAndApplyAsync()
    {
        var share = _selected;
        if (share == null) return;

        var error = ValidateForUse(share);
        if (error != null)
        {
            ShowEditorError(error);
            return;
        }

        ClearEditorError();
        if (!SaveConfig(out var saveError))
        {
            ShowEditorError(saveError!);
            return;
        }

        if (share.IsRunning && share.HasPendingChanges)
        {
            await RestartShareAsync(share);
        }
        else if (share.IsRunning)
        {
            SetStatus($"已保存「{share.DisplayName}」的配置，运行中的服务无需重启", false);
        }
        else
        {
            SetStatus($"已保存共享「{share.DisplayName}」的配置", false);
        }
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage.Text = message;
        StatusMessage.ToolTip = message;
        StatusDot.Fill = (Brush)FindResource(isError ? "DangerBrush" : "AccentBrush");
    }

    // ---------- 按钮事件 ----------

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        await RunLifecycleAsync(async () =>
        {
            var share = _selected;
            if (share == null) return;

            var error = ValidateForUse(share);
            if (error != null)
            {
                ShowEditorError(error);
                return;
            }

            ClearEditorError();

            if (share.IsRunning)
            {
                if (share.HasPendingChanges) await SaveAndApplyAsync();
                else await RestartShareAsync(share);
                return;
            }

            if (!SaveConfig(out var saveError))
            {
                ShowEditorError(saveError!);
                return;
            }

            await StartShareAsync(share);
        });
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        await RunLifecycleAsync(async () =>
        {
            var share = _selected;
            if (share != null) await StopShareAsync(share);
        });
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        await RunLifecycleAsync(SaveAndApplyAsync);
    }

    private async void StartAllButton_Click(object sender, RoutedEventArgs e)
    {
        await RunLifecycleAsync(StartAllSharesAsync);
    }

    private async void StopAllButton_Click(object sender, RoutedEventArgs e)
    {
        await RunLifecycleAsync(StopAllSharesAsync);
    }

    private async Task StartAllSharesAsync()
    {
        var targets = _shares.Where(s => !s.IsRunning).ToList();
        if (targets.Count == 0)
        {
            SetStatus("所有共享都已在运行", false);
            return;
        }

        var started = 0;
        foreach (var share in targets)
        {
            if (await StartShareAsync(share, showStatus: false)) started++;
        }

        var failed = targets.Count - started;
        SetStatus(
            failed == 0
                ? $"已启动 {started} 个共享"
                : $"启动完成：{started} 个成功，{failed} 个失败，请查看左侧状态",
            failed > 0);
    }

    private async Task StopAllSharesAsync()
    {
        var targets = _shares.Where(s => s.IsRunning || _servers.ContainsKey(s.Id)).ToList();
        if (targets.Count == 0)
        {
            SetStatus("当前没有运行中的共享", false);
            return;
        }

        foreach (var share in targets) await StopShareAsync(share, showStatus: false);
        SetStatus($"已停止全部共享（{targets.Count} 个）", false);
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        if (_closing) return;

        var usedPorts = _shares.Select(s => s.Port).ToList();
        var startPort = usedPorts.Count == 0 ? 8080 : Math.Clamp(usedPorts.Max() + 1, 8080, 65535);
        var port = NetworkHelper.FindFreePort(startPort, usedPorts);

        var root = _shares.LastOrDefault()?.RootPath;
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var downloads = Path.Combine(userProfile, "Downloads");
            root = Directory.Exists(downloads) ? downloads : userProfile;
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) root = AppContext.BaseDirectory;
        }

        var baseName = "新共享";
        var name = baseName;
        var suffix = 2;
        while (_shares.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{baseName} {suffix++}";

        var share = new ShareConfig
        {
            Name = name,
            Port = port,
            RootPath = root,
            AllowWrite = true,
            Enabled = true
        };

        _suppressAutoSave = true;
        try
        {
            AttachShare(share);
            ShareList.SelectedItem = share;
            ShareList.ScrollIntoView(share);
        }
        finally
        {
            _suppressAutoSave = false;
        }

        RightTabs.SelectedIndex = 0;
        SaveConfig(out _);
        UpdateSummary();
        UpdateActionState();
        SetStatus($"已新建共享「{share.DisplayName}」，端口 {port}，请确认配置后启动", false);

        Dispatcher.BeginInvoke(new Action(() =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        }), DispatcherPriority.Input);
    }

    private async void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var share = _selected;
        if (share == null || _closing) return;

        var result = MessageBox.Show(
            this,
            $"确定删除共享配置「{share.DisplayName}」吗？\n\n只会删除配置，不会删除“{share.RootPath}”中的任何文件。",
            "删除共享配置",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);

        if (result != MessageBoxResult.OK) return;

        await RunLifecycleAsync(async () =>
        {
            if (share.IsRunning || _servers.ContainsKey(share.Id))
            {
                await StopShareAsync(share, showStatus: false);
            }

            var index = _shares.IndexOf(share);
            share.PropertyChanged -= Share_PropertyChanged;
            _shares.Remove(share);

            if (_shares.Count > 0)
            {
                ShareList.SelectedIndex = Math.Min(Math.Max(index, 0), _shares.Count - 1);
            }
            else
            {
                ShareList.SelectedIndex = -1;
                _selected = null;
                EditorPanel.DataContext = null;
                UpdateActionState();
            }

            SaveConfig(out _);
            UpdateSummary();
            SetStatus($"已删除共享配置「{share.DisplayName}」", false);
        });
    }

    private void BrowseFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var share = _selected;
        if (share == null) return;

        var dialog = new OpenFolderDialog
        {
            Title = "选择共享根目录",
            Multiselect = false
        };

        if (Directory.Exists(share.RootPath)) dialog.InitialDirectory = share.RootPath;

        if (dialog.ShowDialog(this) == true)
        {
            share.RootPath = dialog.FolderName;
            ClearEditorError();
        }
    }

    private void OpenRootFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var share = _selected;
        if (share == null) return;

        if (!Directory.Exists(share.RootPath))
        {
            ShowEditorError("目录不存在，请重新选择");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{share.RootPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowEditorError($"无法打开目录：{ex.Message}");
        }
    }

    private void OpenBrowserButton_Click(object sender, RoutedEventArgs e)
    {
        var share = _selected;
        if (share == null) return;

        if (!share.IsRunning || string.IsNullOrEmpty(share.LocalUrl))
        {
            ShowEditorError("请先启动共享");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = share.LocalUrl, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus($"无法打开浏览器：{ex.Message}", true);
        }
    }

    private void CopyAddressButton_Click(object sender, RoutedEventArgs e)
    {
        var share = _selected;
        if (share == null) return;

        if (!share.IsRunning || string.IsNullOrEmpty(share.PrimaryUrl))
        {
            ShowEditorError("请先启动共享");
            return;
        }

        try
        {
            Clipboard.SetText(share.PrimaryUrl);
            SetStatus($"已复制访问地址：{share.PrimaryUrl}", false);
        }
        catch (Exception ex)
        {
            SetStatus($"复制失败：{ex.Message}", true);
        }
    }
}
