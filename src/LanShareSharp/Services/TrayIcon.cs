using System.Drawing;
using System.Windows.Forms;

namespace LanShareSharp.Services;

/// <summary>
/// 系统托盘图标：左键/双击显示主窗口，右键菜单可显示主窗口、启动/停止全部共享、退出。
/// 使用 WinForms NotifyIcon（与 WPF 同处 UI 线程，WPF Dispatcher 负责消息泵）。
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private const int MaxTooltipLength = 63;

    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private readonly bool _ownsIcon;
    private readonly ToolStripMenuItem _startAllItem;
    private readonly ToolStripMenuItem _stopAllItem;
    private bool _disposed;

    public event Action? ShowRequested;
    public event Action? StartAllRequested;
    public event Action? StopAllRequested;
    public event Action? ExitRequested;

    public TrayIcon(string title)
    {
        (_icon, _ownsIcon) = LoadIcon();

        var menu = new ContextMenuStrip();
        var showItem = new ToolStripMenuItem("显示主窗口");
        showItem.Click += (_, _) => ShowRequested?.Invoke();

        _startAllItem = new ToolStripMenuItem("启动全部共享");
        _startAllItem.Click += (_, _) => StartAllRequested?.Invoke();

        _stopAllItem = new ToolStripMenuItem("停止全部共享");
        _stopAllItem.Click += (_, _) => StopAllRequested?.Invoke();

        var exitItem = new ToolStripMenuItem("退出 LanShareSharp");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(showItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_startAllItem);
        menu.Items.Add(_stopAllItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = Truncate(title, MaxTooltipLength),
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => ShowRequested?.Invoke();
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowRequested?.Invoke();
        };
    }

    public void UpdateStatus(string tooltip, bool canStartAll, bool canStopAll)
    {
        if (_disposed) return;
        _notifyIcon.Text = Truncate(tooltip, MaxTooltipLength);
        _startAllItem.Enabled = canStartAll;
        _stopAllItem.Enabled = canStopAll;
    }

    public void ShowBalloon(string title, string text)
    {
        if (_disposed) return;
        _notifyIcon.ShowBalloonTip(3000, title, text, ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        if (_ownsIcon) _icon.Dispose();
    }

    private static (Icon Icon, bool Owns) LoadIcon()
    {
        try
        {
            var processPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(processPath))
            {
                var icon = Icon.ExtractAssociatedIcon(processPath);
                if (icon != null) return (icon, true);
            }
        }
        catch
        {
            // 退回系统默认图标
        }

        return (SystemIcons.Application, false);
    }

    private static string Truncate(string text, int maxLength)
    {
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}
