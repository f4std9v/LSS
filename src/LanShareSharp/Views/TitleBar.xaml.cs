using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LanShareSharp.Views;

/// <summary>自定义无边框标题栏：品牌、版本号、拖动/双击最大化、最小化/最大化·还原/关闭按钮。</summary>
public partial class TitleBar : UserControl
{
    private const string MaximizeGeometry = "M 0,0 H 11 V 11 H 0 Z";
    private const string RestoreGeometry = "M 3,0 H 11 V 8 M 0,3 H 8 V 11 H 0 Z";

    private Window? _window;

    public TitleBar()
    {
        InitializeComponent();

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = version != null
            ? $"v{version.Major}.{version.Minor}.{version.Build}"
            : "v1.0.0";

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>标题栏右侧按钮区域，供主窗口 WM_NCHITTEST 命中测试使用。</summary>
    public FrameworkElement ButtonsPanel => TitleBarButtons;

    public bool IsMaximized => (_window ?? Window.GetWindow(this))?.WindowState == WindowState.Maximized;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_window != null) _window.StateChanged -= Window_StateChanged;
        _window = Window.GetWindow(this);
        if (_window != null)
        {
            _window.StateChanged += Window_StateChanged;
            UpdateMaximizeState();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_window != null) _window.StateChanged -= Window_StateChanged;
        _window = null;
    }

    private void Window_StateChanged(object? sender, EventArgs e) => UpdateMaximizeState();

    private void UpdateMaximizeState()
    {
        var window = _window ?? Window.GetWindow(this);
        var maximized = window != null && window.WindowState == WindowState.Maximized;
        MaxIcon.Data = Geometry.Parse(maximized ? RestoreGeometry : MaximizeGeometry);
        MaxRestoreBtn.ToolTip = maximized ? "还原" : "最大化";
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var window = _window ?? Window.GetWindow(this);
        if (window == null) return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize(window);
            e.Handled = true;
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { window.DragMove(); }
            catch (InvalidOperationException) { /* 鼠标已释放或窗口状态变化 */ }
        }
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e)
    {
        var window = _window ?? Window.GetWindow(this);
        if (window != null) window.WindowState = WindowState.Minimized;
    }

    private void BtnMaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        var window = _window ?? Window.GetWindow(this);
        if (window != null) ToggleMaximize(window);
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        var window = _window ?? Window.GetWindow(this);
        window?.Close();
    }

    private static void ToggleMaximize(Window window)
    {
        window.WindowState = window.WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }
}
