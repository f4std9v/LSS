using System.Windows;
using System.Windows.Threading;
using LanShareSharp.Services;
using LanShareSharp.Views;

namespace LanShareSharp;

public partial class App : Application
{
    private SingleInstance? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);

        var singleInstance = new SingleInstance();
        if (!singleInstance.TryAcquire())
        {
            // 已有实例在运行（可能已最小化到托盘）：通知它显示主窗口，然后本进程直接退出
            singleInstance.NotifyExisting();
            singleInstance.Dispose();
            Shutdown();
            return;
        }

        _singleInstance = singleInstance;

        var window = new MainWindow();
        MainWindow = window;
        singleInstance.StartListening(() => Dispatcher.BeginInvoke(new Action(window.RestoreFromTray)));
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        _singleInstance = null;
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"程序遇到未处理的错误：\n{e.Exception.Message}",
            "LanShareSharp",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
