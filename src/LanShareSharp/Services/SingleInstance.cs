using System.Threading;

namespace LanShareSharp.Services;

/// <summary>
/// 单实例控制：命名互斥量保证同一 Windows 会话只运行一个 LanShareSharp；
/// 命名事件用于第二个实例通知已运行实例恢复/显示主窗口（包括从托盘唤醒）。
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public const string DefaultMutexName = @"Local\LanShareSharp.SingleInstance.Mutex";
    public const string DefaultEventName = @"Local\LanShareSharp.SingleInstance.Open";

    private readonly string _mutexName;
    private readonly string _eventName;

    private Mutex? _mutex;
    private EventWaitHandle? _openEvent;
    private RegisteredWaitHandle? _registration;
    private Action? _onOpen;
    private bool _disposed;

    public SingleInstance(string mutexName = DefaultMutexName, string eventName = DefaultEventName)
    {
        _mutexName = mutexName;
        _eventName = eventName;
    }

    /// <summary>当前对象是否持有单实例锁（即本进程是首个实例）。</summary>
    public bool IsOwner => _mutex != null;

    /// <summary>
    /// 尝试成为首个实例。成功时同时创建唤醒事件；失败时说明已有实例在运行。
    /// </summary>
    public bool TryAcquire()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(SingleInstance));
        if (_mutex != null) return true;

        var mutex = new Mutex(initiallyOwned: true, _mutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return false;
        }

        _mutex = mutex;
        _openEvent = new EventWaitHandle(false, EventResetMode.AutoReset, _eventName);
        return true;
    }

    /// <summary>在首个实例中开始监听“唤醒窗口”信号；回调在线程池线程触发，调用方需切回 UI 线程。</summary>
    public void StartListening(Action onOpen)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(SingleInstance));
        if (_mutex == null || _openEvent == null)
            throw new InvalidOperationException("只有首个实例可以监听唤醒事件");

        _onOpen = onOpen;
        _registration = ThreadPool.RegisterWaitForSingleObject(
            _openEvent,
            (_, timedOut) =>
            {
                if (timedOut) return;
                try { _onOpen?.Invoke(); } catch { /* 回调异常不影响监听线程 */ }
            },
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    /// <summary>由第二个实例调用：通知已运行实例显示窗口。事件尚未创建时短暂重试。</summary>
    public bool NotifyExisting()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                using var handle = EventWaitHandle.OpenExisting(_eventName);
                return handle.Set();
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                Thread.Sleep(50);
            }
            catch (Exception)
            {
                return false;
            }
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _registration?.Unregister(null);
        _registration = null;
        _openEvent?.Dispose();
        _openEvent = null;
        _onOpen = null;

        if (_mutex != null)
        {
            try { _mutex.ReleaseMutex(); } catch { /* 非持有线程或已释放 */ }
            _mutex.Dispose();
            _mutex = null;
        }
    }
}
