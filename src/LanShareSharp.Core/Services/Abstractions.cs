using LanShareSharp.Models;

namespace LanShareSharp.Services;

/// <summary>已启动的共享宿主抽象：WPF 管理端与 CLI 都只依赖该接口。</summary>
public interface IShareHost : IAsyncDisposable
{
    ShareConfig Snapshot { get; }
    int Port { get; }
    string LocalUrl { get; }
    string PrimaryUrl { get; }
    string UrlsText { get; }
}

/// <summary>共享宿主工厂：默认实现为基于 Kestrel 的 ShareServerFactory，后续可替换为其他宿主实现。</summary>
public interface IShareHostFactory
{
    Task<IShareHost> StartAsync(ShareConfig config, CancellationToken cancellationToken = default);
}

/// <summary>配置存储抽象：WPF 与 CLI 共用，可替换为其他持久化实现。</summary>
public interface IShareConfigStore
{
    string DataDirectory { get; }
    string ConfigPath { get; }
    IReadOnlyList<ShareConfig> Load(out string? warning);
    void Save(IEnumerable<ShareConfig> shares);
}
