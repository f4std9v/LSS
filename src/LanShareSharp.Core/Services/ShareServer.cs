using System.Net.Sockets;
using LanShareSharp.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LanShareSharp.Services;

public sealed class ShareStartException : Exception
{
    public ShareStartException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>一个共享对应一个独立 Kestrel 实例：独占一个端口，只服务一个根目录。</summary>
public sealed class ShareServer : IShareHost
{
    private readonly WebApplication _app;

    public ShareConfig Snapshot { get; }
    public int Port => Snapshot.Port;
    public string LocalUrl { get; }
    public string PrimaryUrl { get; }
    public string UrlsText { get; }

    private ShareServer(WebApplication app, ShareConfig snapshot, string localUrl, string primaryUrl, string urlsText)
    {
        _app = app;
        Snapshot = snapshot;
        LocalUrl = localUrl;
        PrimaryUrl = primaryUrl;
        UrlsText = urlsText;
    }

    public static async Task<ShareServer> StartAsync(ShareConfig config, CancellationToken cancellationToken = default)
    {
        var validationError = config.Validate();
        if (validationError != null) throw new InvalidOperationException(validationError);

        var snapshot = config.Clone();

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
            EnvironmentName = Environments.Production,
            ContentRootPath = AppContext.BaseDirectory
        });

        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.None);

        // 允许一次选中大量文件后通过表单 POST 流式打包下载
        builder.Services.Configure<FormOptions>(options =>
        {
            options.ValueCountLimit = 8192;
            options.ValueLengthLimit = 8192;
            options.MultipartBodyLengthLimit = 1024 * 1024;
        });

        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;

            // 大文件上传/下载不设请求体上限，也不因低速连接被 Kestrel 主动断开
            options.Limits.MaxRequestBodySize = null;
            options.Limits.MinRequestBodyDataRate = null;
            options.Limits.MinResponseDataRate = null;
            options.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(10);
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(30);

            options.ListenAnyIP(snapshot.Port, listenOptions =>
            {
                // 浏览器对 HTTP/1.1 每个源可并发约 6 条连接，正好用于多文件并发传输
                listenOptions.Protocols = HttpProtocols.Http1;
            });

            // ZipArchive 在释放条目时会同步写入极小的数据描述符；大块文件数据仍全部异步写出
            options.AllowSynchronousIO = true;
        });

        var app = builder.Build();
        WebApi.Map(app, snapshot);

        try
        {
            await app.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            try { await app.DisposeAsync().ConfigureAwait(false); } catch { /* ignore */ }
            throw new ShareStartException(NetworkHelper.GetFriendlyStartError(ex, snapshot.Port), ex);
        }

        var (localUrl, primaryUrl, urlsText) = NetworkHelper.BuildUrls(snapshot.Port);
        return new ShareServer(app, snapshot, localUrl, primaryUrl, urlsText);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await _app.StopAsync(cts.Token).ConfigureAwait(false);
        }
        catch
        {
            // 忽略停止过程中的超时/取消
        }

        try { await _app.DisposeAsync().ConfigureAwait(false); } catch { /* ignore */ }
    }
}

/// <summary>默认的共享宿主工厂：基于 Kestrel 的 <see cref="ShareServer"/>。</summary>
public sealed class ShareServerFactory : IShareHostFactory
{
    public async Task<IShareHost> StartAsync(ShareConfig config, CancellationToken cancellationToken = default)
    {
        return await ShareServer.StartAsync(config, cancellationToken).ConfigureAwait(false);
    }
}
