using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LanShareSharp.Services;
using LanShareSharp.Views;

namespace LanShareSharp.Test;

/// <summary>离屏 UI 冒烟测试：主题资源、自定义标题栏、最大化/最小化图标、主窗口布局与渲染。</summary>
internal static class UiSmokeTests
{
    public static bool Run()
    {
        TestRunner.Section("ui-smoke");
        var before = TestRunner.Failures;

        var thread = new Thread(() =>
        {
            try
            {
                RunOnSta();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  FAIL  ui-smoke: 抛异常 {ex.GetType().Name}: {ex.Message}");
                TestRunner.Failures++;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        return TestRunner.Failures == before;
    }

    private static void RunOnSta()
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (app.Resources.MergedDictionaries.Count == 0)
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/LanShareSharp;component/Themes/DarkTheme.xaml", UriKind.Absolute)
            });
        }

        // 1) 标题栏与窗口按钮（最小化 / 最大化·还原 / 关闭）
        var titleBar = new TitleBar();
        titleBar.Measure(new Size(900, 38));
        titleBar.Arrange(new Rect(0, 0, 900, 38));
        titleBar.UpdateLayout();

        var minBtn = titleBar.FindName("MinimizeBtn") as Button;
        var maxBtn = titleBar.FindName("MaxRestoreBtn") as Button;
        var closeBtn = titleBar.FindName("CloseBtn") as Button;
        var maxIcon = titleBar.FindName("MaxIcon") as System.Windows.Shapes.Path;

        TestRunner.Check("标题栏包含最小化/最大化还原/关闭三个按钮", minBtn != null && maxBtn != null && closeBtn != null);
        TestRunner.Check("标题栏按钮热区为 46×32",
            minBtn != null && maxBtn != null && closeBtn != null
            && Math.Abs(minBtn.ActualWidth - 46) < 0.6 && Math.Abs(minBtn.ActualHeight - 32) < 0.6
            && Math.Abs(closeBtn.ActualWidth - 46) < 0.6 && Math.Abs(closeBtn.ActualHeight - 32) < 0.6,
            $"{minBtn?.ActualWidth:0.#}x{minBtn?.ActualHeight:0.#}");
        TestRunner.Check("右侧按钮面板总宽度 138", Math.Abs(titleBar.ButtonsPanel.ActualWidth - 138) < 0.8, titleBar.ButtonsPanel.ActualWidth.ToString("0.#"));
        var maxBounds = maxIcon?.Data?.Bounds;
        TestRunner.Check("标题栏版本号显示为 v1.1", titleBar.FindName("VersionText") is TextBlock versionText && versionText.Text == "v1.1", (titleBar.FindName("VersionText") as TextBlock)?.Text);
        TestRunner.Check("默认最大化图标为 11×11 方框 Path",
            maxBounds != null && Math.Abs(maxBounds.Value.Width - 11) < 0.01 && Math.Abs(maxBounds.Value.Height - 11) < 0.01,
            maxIcon?.Data?.ToString());
        TestRunner.Check("按钮样式已解析", ReferenceEquals(minBtn?.Style, app.FindResource("TitleBarButtonStyle")) && ReferenceEquals(closeBtn?.Style, app.FindResource("TitleBarCloseButtonStyle")));

        var titleBitmap = Render(titleBar, 900, 38);
        TestRunner.Check("标题栏离屏渲染非空白", !IsBlank(titleBitmap));
        SavePng(titleBitmap, "ui-smoke-titlebar.png");

        // 2) 主窗口结构与离屏渲染
        var tempDir = TestRunner.TempDir("ui");
        try
        {
            var store = new ConfigStore(tempDir);
            var window = new MainWindow(store, autoStart: false);

            TestRunner.Check("主窗口使用 BaseWindowStyle", ReferenceEquals(window.Style, app.FindResource("BaseWindowStyle")));
            TestRunner.Check("主窗口无系统边框（WindowStyle=None）", window.WindowStyle == WindowStyle.None);

            var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(window);
            TestRunner.Check("WindowChrome 标题栏高度 38", chrome != null && Math.Abs(chrome.CaptionHeight - 38) < 0.01, chrome?.CaptionHeight.ToString());
            TestRunner.Check("主窗口已设置软件图标", window.Icon != null);
            TestRunner.Check("主窗口最小尺寸合理", window.MinWidth >= 900 && window.MinHeight >= 600, $"{window.MinWidth}x{window.MinHeight}");

            var tabs = window.FindName("RightTabs") as TabControl;
            TestRunner.Check("右侧标签页包含 共享设置 / 使用说明 / 偏好设置 / DDNS 同步",
                tabs != null && tabs.Items.Count == 4
                && ((TabItem)tabs.Items[0]).Header?.ToString() == "共享设置"
                && ((TabItem)tabs.Items[1]).Header?.ToString() == "使用说明"
                && ((TabItem)tabs.Items[2]).Header?.ToString() == "偏好设置"
                && ((TabItem)tabs.Items[3]).Header?.ToString() == "DDNS 同步");
            TestRunner.Check("偏好设置页包含开机启动与托盘开关",
                window.FindName("StartWithWindowsCheckBox") is CheckBox
                && window.FindName("MinimizeToTrayCheckBox") is CheckBox
                && window.FindName("DataDirectoryText") is TextBlock
                && window.FindName("ConfigFilePathText") is TextBlock);
            TestRunner.Check("DDNS 同步页包含阿里云与内外网切换控件",
                window.FindName("AliyunAccessKeyIdBox") is TextBox
                && window.FindName("AliyunAccessKeySecretBox") is PasswordBox
                && window.FindName("AliyunDomainBox") is TextBox
                && window.FindName("AliyunRecordPrefixBox") is TextBox
                && window.FindName("AliyunLoadRecordsButton") is Button
                && window.FindName("AliyunSyncNowButton") is Button
                && window.FindName("AliyunAutoSyncCheckBox") is CheckBox
                && window.FindName("AliyunRecordsList") is ListBox
                && window.FindName("AliyunStatusText") is TextBlock
                && window.FindName("AliyunUseLanIpCheckBox") is CheckBox
                && window.FindName("AliyunLanIpList") is ListBox
                && window.FindName("AliyunRefreshLanIpButton") is Button
                && window.FindName("AliyunTargetText") is TextBlock);
            TestRunner.Check("主窗口嵌入自定义标题栏", window.FindName("TitleBarControl") is TitleBar);

            // 外网/内网切换联动：勾选后显示内网 IP 面板，目标预览切换为内网 IP；取消后恢复外网
            if (window.FindName("AliyunUseLanIpCheckBox") is CheckBox lanToggle
                && window.FindName("AliyunLanIpList") is ListBox lanList
                && window.FindName("AliyunLanIpPanel") is FrameworkElement lanPanel
                && window.FindName("AliyunTargetText") is TextBlock targetText)
            {
                lanList.ItemsSource = new[] { "192.168.1.50" };
                lanList.SelectedIndex = 0;
                lanToggle.IsChecked = true;
                TestRunner.Check("勾选内网解析后显示内网 IP 面板并预览内网目标",
                    lanPanel.Visibility == Visibility.Visible && targetText.Text.Contains("内网") && targetText.Text.Contains("192.168.1.50"),
                    targetText.Text);
                lanToggle.IsChecked = false;
                TestRunner.Check("取消勾选后恢复外网解析目标",
                    lanPanel.Visibility == Visibility.Collapsed && targetText.Text.Contains("外网") && targetText.Text.Contains("保持现状"),
                    targetText.Text);
            }
            else
            {
                TestRunner.Check("内网解析切换控件存在", false);
            }

            if (window.Content is FrameworkElement root)
            {
                root.Measure(new Size(1240, 800));
                root.Arrange(new Rect(0, 0, 1240, 800));
                root.UpdateLayout();

                TestRunner.Check("主界面在 1240×800 下完成布局",
                    root.ActualWidth >= 1239 && root.ActualHeight >= 799,
                    $"{root.ActualWidth:0.#}x{root.ActualHeight:0.#}");

                var bitmap = Render(root, 1240, 800);
                TestRunner.Check("主界面离屏渲染非空白", !IsBlank(bitmap));
                SavePng(bitmap, "ui-smoke-mainwindow.png");
                TestRunner.Info($"截图: {Path.Combine(AppContext.BaseDirectory, "ui-smoke-mainwindow.png")}");

                if (tabs != null)
                {
                    tabs.SelectedIndex = 2;
                    root.Measure(new Size(1240, 800));
                    root.Arrange(new Rect(0, 0, 1240, 800));
                    root.UpdateLayout();
                    var prefsBitmap = Render(root, 1240, 800);
                    TestRunner.Check("偏好设置页离屏渲染非空白", !IsBlank(prefsBitmap));
                    SavePng(prefsBitmap, "ui-smoke-preferences.png");

                    // 独立标签页：DDNS 同步（阿里云解析 + 内外网地址类型）
                    tabs.SelectedIndex = 3;
                    root.Measure(new Size(1240, 800));
                    root.Arrange(new Rect(0, 0, 1240, 800));
                    root.UpdateLayout();
                    var ddnsBitmap = Render(root, 1240, 800);
                    TestRunner.Check("DDNS 同步页离屏渲染非空白", !IsBlank(ddnsBitmap));
                    SavePng(ddnsBitmap, "ui-smoke-ddns.png");
                    TestRunner.Info($"截图: {Path.Combine(AppContext.BaseDirectory, "ui-smoke-ddns.png")}");

                    if (tabs.SelectedContent is DependencyObject selectedContent)
                    {
                        var scrollViewer = FindDescendant<ScrollViewer>(selectedContent);
                        if (scrollViewer != null)
                        {
                            scrollViewer.ScrollToEnd();
                            root.UpdateLayout();
                            var bottomBitmap = Render(root, 1240, 800);
                            TestRunner.Check("DDNS 同步页底部（阿里云账号与解析记录）离屏渲染非空白", !IsBlank(bottomBitmap));
                            SavePng(bottomBitmap, "ui-smoke-ddns-bottom.png");
                        }
                        else
                        {
                            TestRunner.Check("DDNS 同步页存在可滚动容器", false);
                        }
                    }
                }
            }
            else
            {
                TestRunner.Check("主界面根元素存在", false);
            }
        }
        finally
        {
            TestRunner.Cleanup(tempDir);
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private static RenderTargetBitmap Render(Visual visual, int width, int height)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static bool IsBlank(BitmapSource bitmap)
    {
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0 || pixels[i + 1] != 0 || pixels[i + 2] != 0 || pixels[i + 3] != 0)
                return false;
        }
        return true;
    }

    private static void SavePng(BitmapSource bitmap, string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, fileName);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }
}
