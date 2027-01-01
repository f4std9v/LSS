using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace LanShareSharp.Services;

/// <summary>获取本机公网 IPv4：依次尝试多个公共回显服务，任一成功即返回。</summary>
public sealed class PublicIpService
{
    public static readonly IReadOnlyList<string> DefaultEndpoints = new[]
    {
        "https://4.ipw.cn",
        "https://api.ipify.org",
        "https://ifconfig.me/ip",
        "https://icanhazip.com",
        "https://myip.ipip.net"
    };

    private static readonly Regex Ipv4Regex = new(@"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])", RegexOptions.Compiled);

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly IReadOnlyList<string> _endpoints;

    public PublicIpService(HttpClient? httpClient = null, IEnumerable<string>? endpoints = null)
    {
        _ownsHttpClient = httpClient == null;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        var custom = endpoints?.Where(e => !string.IsNullOrWhiteSpace(e)).ToList();
        _endpoints = custom is { Count: > 0 } ? custom : DefaultEndpoints;
    }

    public async Task<string> GetPublicIpAsync(CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();

        foreach (var endpoint in _endpoints)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var host = Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ? uri.Host : endpoint;

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
                request.Headers.TryAddWithoutValidation("User-Agent", "LanShareSharp-DDNS/1.0");
                request.Headers.TryAddWithoutValidation("Accept", "text/plain, */*");

                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    errors.Add($"{host}: HTTP {(int)response.StatusCode}");
                    continue;
                }

                var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var ip = ExtractIpv4(text);
                if (ip != null) return ip;

                errors.Add($"{host}: 返回内容不是 IPv4");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                errors.Add($"{host}: {ex.Message}");
            }
        }

        throw new InvalidOperationException("获取公网 IP 失败，请检查网络连接：" + string.Join("；", errors));
    }

    private static string? ExtractIpv4(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var trimmed = text.Trim();
        if (IPAddress.TryParse(trimmed, out var direct) && direct.AddressFamily == AddressFamily.InterNetwork)
            return direct.ToString();

        var match = Ipv4Regex.Match(trimmed);
        if (match.Success && IPAddress.TryParse(match.Value, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
            return parsed.ToString();

        return null;
    }

    public void Dispose()
    {
        if (_ownsHttpClient) _httpClient.Dispose();
    }
}
