using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LanShareSharp.Services;

/// <summary>阿里云云解析 DNS（AliDNS 2015-01-09 RPC API）同步配置。</summary>
public sealed class AliyunDnsSettings
{
    public string AccessKeyId { get; set; } = string.Empty;
    public string AccessKeySecret { get; set; } = string.Empty;

    /// <summary>主域名，例如 doer.ltd。</summary>
    public string DomainName { get; set; } = string.Empty;

    /// <summary>主机记录，默认 lss（即 lss.主域名），也可填 www、download、@ 等。</summary>
    public string RecordPrefix { get; set; } = "lss";

    /// <summary>true 时把域名解析为本机内网 IP（仅局域网访问）；false 时解析为公网 IP（默认，保持现状）。</summary>
    public bool UseLanIp { get; set; }

    /// <summary>内网模式下使用的局域网 IPv4；留空时自动取第一个可用的内网地址。</summary>
    public string LanIp { get; set; } = string.Empty;

    public string NormalizedPrefix()
    {
        var rr = (RecordPrefix ?? string.Empty).Trim();
        return rr.Length == 0 ? "@" : rr;
    }

    /// <summary>校验并规范化可用于内网解析的 IPv4；拒绝回环、0.0.0.0/8、APIPA、组播与广播地址。</summary>
    public static string? NormalizeLanIp(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return null;
        if (!IPAddress.TryParse(ip.Trim(), out var address) || address.AddressFamily != AddressFamily.InterNetwork) return null;

        var bytes = address.GetAddressBytes();
        if (bytes[0] == 0 || bytes[0] == 127 || bytes[0] >= 224) return null;
        if (bytes[0] == 169 && bytes[1] == 254) return null; // APIPA 自动私有地址
        if (bytes[0] == 255 && bytes[1] == 255 && bytes[2] == 255 && bytes[3] == 255) return null;

        return address.ToString();
    }

    public string RecordFqdn
    {
        get
        {
            var domain = (DomainName ?? string.Empty).Trim();
            var rr = NormalizedPrefix();
            return rr == "@" ? domain : $"{rr}.{domain}";
        }
    }

    /// <summary>返回 null 表示配置可用于调用；否则返回中文提示。</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(AccessKeyId)) return "请填写 AccessKey ID";
        if (string.IsNullOrWhiteSpace(AccessKeySecret)) return "请填写 AccessKey Secret";

        var domain = (DomainName ?? string.Empty).Trim();
        if (domain.Length == 0) return "请填写阿里云域名，例如 doer.ltd";
        if (domain.Contains("://", StringComparison.Ordinal) || domain.Contains('/') || domain.Contains('\\') || domain.Any(char.IsWhiteSpace))
            return "域名格式不正确，请只填写主域名，例如 doer.ltd";
        if (!domain.Contains('.') || domain.StartsWith('.') || domain.EndsWith('.'))
            return "域名格式不正确，请只填写主域名，例如 doer.ltd";

        var rr = NormalizedPrefix();
        if (rr.Any(char.IsWhiteSpace) || rr.Contains('/') || rr.Contains('\\'))
            return "主机记录格式不正确，例如 www、@ 或 download";

        if (UseLanIp && !string.IsNullOrWhiteSpace(LanIp) && NormalizeLanIp(LanIp) == null)
            return "内网 IP 格式不正确，请重新选择或留空自动检测";

        return null;
    }
}

public sealed record AliyunDnsRecord(
    string RecordId,
    string RR,
    string Type,
    string Value,
    string? Line,
    long Ttl,
    string? DomainName,
    string? Remark = null);

public enum AliyunDnsSyncAction
{
    Unchanged,
    Updated,
    Created
}

public sealed record AliyunDnsSyncResult(
    AliyunDnsSyncAction Action,
    string DomainName,
    string RecordPrefix,
    string Ip,
    IReadOnlyList<AliyunDnsRecord> Records,
    bool Skipped = false)
{
    public string RecordFqdn => RecordPrefix == "@" ? DomainName : $"{RecordPrefix}.{DomainName}";
}

/// <summary>阿里云解析 DNS 客户端抽象，便于单元测试替换。</summary>
public interface IAliyunDnsClient
{
    Task<IReadOnlyList<AliyunDnsRecord>> DescribeDomainRecordsAsync(string domainName, string? type = "A", CancellationToken cancellationToken = default);

    Task<AliyunDnsRecord> AddDomainRecordAsync(string domainName, string rr, string value, long ttl = 600, CancellationToken cancellationToken = default);

    Task<AliyunDnsRecord> UpdateDomainRecordAsync(string recordId, string rr, string type, string value, long ttl = 600, CancellationToken cancellationToken = default);

    /// <summary>更新解析记录备注（UpdateDomainRecordRemark）。</summary>
    Task UpdateDomainRecordRemarkAsync(string recordId, string remark, CancellationToken cancellationToken = default);
}

public sealed class AliyunDnsException : Exception
{
    public string Code { get; }
    public string? RequestId { get; }
    public int HttpStatus { get; }

    public AliyunDnsException(string code, string message, string? requestId = null, int httpStatus = 0)
        : base(message)
    {
        Code = code;
        RequestId = requestId;
        HttpStatus = httpStatus;
    }
}

/// <summary>
/// 阿里云 RPC 签名（SignatureVersion 1.0 / HMAC-SHA1）。
/// 官方文档同时提供 .NET SDK（AlibabaCloud.SDK.Alidns20150109）；
/// 这里直接实现公开的 RPC 签名协议，避免为单个域名解析功能引入额外依赖，且可完全离线测试。
/// </summary>
public static class AliyunRpcSigner
{
    /// <summary>RFC 3986 百分号编码：仅保留 A-Z a-z 0-9 - _ . ~。</summary>
    public static string PercentEncode(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        var bytes = Encoding.UTF8.GetBytes(value);
        var sb = new StringBuilder(bytes.Length * 3);
        foreach (var b in bytes)
        {
            if ((b >= 'A' && b <= 'Z') || (b >= 'a' && b <= 'z') || (b >= '0' && b <= '9')
                || b == '-' || b == '_' || b == '.' || b == '~')
            {
                sb.Append((char)b);
            }
            else
            {
                sb.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return sb.ToString();
    }

    public static string BuildCanonicalQuery(IEnumerable<KeyValuePair<string, string>> parameters)
    {
        return string.Join("&", parameters
            .Select(p => new KeyValuePair<string, string>(PercentEncode(p.Key), PercentEncode(p.Value)))
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value}"));
    }

    public static string Sign(string accessKeySecret, string httpMethod, string canonicalQuery)
    {
        var stringToSign = $"{httpMethod.ToUpperInvariant()}&{PercentEncode("/")}&{PercentEncode(canonicalQuery)}";
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(accessKeySecret + "&"));
        return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign)));
    }
}

/// <summary>基于阿里云公开 RPC API（Version 2015-01-09）的云解析 DNS 客户端。</summary>
public sealed class AliyunDnsClient : IAliyunDnsClient, IDisposable
{
    public const string DefaultEndpoint = "https://alidns.aliyuncs.com/";
    public const string ApiVersion = "2015-01-09";

    private readonly string _accessKeyId;
    private readonly string _accessKeySecret;
    private readonly string _endpoint;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Func<string> _nonce;

    public AliyunDnsClient(
        string accessKeyId,
        string accessKeySecret,
        HttpClient? httpClient = null,
        string endpoint = DefaultEndpoint,
        Func<DateTimeOffset>? clock = null,
        Func<string>? nonce = null)
    {
        if (string.IsNullOrWhiteSpace(accessKeyId)) throw new ArgumentException("AccessKey ID 不能为空", nameof(accessKeyId));
        if (string.IsNullOrWhiteSpace(accessKeySecret)) throw new ArgumentException("AccessKey Secret 不能为空", nameof(accessKeySecret));

        _accessKeyId = accessKeyId.Trim();
        _accessKeySecret = accessKeySecret;
        _endpoint = endpoint;
        _ownsHttpClient = httpClient == null;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _nonce = nonce ?? (() => Guid.NewGuid().ToString("N"));
    }

    public async Task<IReadOnlyList<AliyunDnsRecord>> DescribeDomainRecordsAsync(string domainName, string? type = "A", CancellationToken cancellationToken = default)
    {
        var results = new List<AliyunDnsRecord>();
        const int pageSize = 500;

        for (var page = 1; page <= 20; page++)
        {
            var parameters = new Dictionary<string, string>
            {
                ["DomainName"] = domainName,
                ["PageNumber"] = page.ToString(CultureInfo.InvariantCulture),
                ["PageSize"] = pageSize.ToString(CultureInfo.InvariantCulture)
            };
            if (!string.IsNullOrWhiteSpace(type)) parameters["Type"] = type!;

            using var doc = await CallAsync("DescribeDomainRecords", parameters, cancellationToken).ConfigureAwait(false);
            var root = doc.RootElement;
            var total = GetInt64(root, "TotalCount") ?? 0;
            var countOnPage = 0;

            if (root.TryGetProperty("DomainRecords", out var recordsNode)
                && recordsNode.ValueKind == JsonValueKind.Object
                && recordsNode.TryGetProperty("Record", out var array)
                && array.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in array.EnumerateArray())
                {
                    countOnPage++;
                    results.Add(new AliyunDnsRecord(
                        GetString(item, "RecordId") ?? string.Empty,
                        GetString(item, "RR") ?? string.Empty,
                        GetString(item, "Type") ?? string.Empty,
                        GetString(item, "Value") ?? string.Empty,
                        GetString(item, "Line"),
                        GetInt64(item, "TTL") ?? 600,
                        GetString(item, "DomainName"),
                        GetString(item, "Remark")));
                }
            }

            if (countOnPage == 0 || results.Count >= total) break;
        }

        return results;
    }

    public async Task<AliyunDnsRecord> AddDomainRecordAsync(string domainName, string rr, string value, long ttl = 600, CancellationToken cancellationToken = default)
    {
        var parameters = new Dictionary<string, string>
        {
            ["DomainName"] = domainName,
            ["RR"] = rr,
            ["Type"] = "A",
            ["Value"] = value,
            ["TTL"] = ttl.ToString(CultureInfo.InvariantCulture)
        };

        using var doc = await CallAsync("AddDomainRecord", parameters, cancellationToken).ConfigureAwait(false);
        var recordId = GetString(doc.RootElement, "RecordId") ?? string.Empty;
        return new AliyunDnsRecord(recordId, rr, "A", value, "default", ttl, domainName);
    }

    public async Task<AliyunDnsRecord> UpdateDomainRecordAsync(string recordId, string rr, string type, string value, long ttl = 600, CancellationToken cancellationToken = default)
    {
        var parameters = new Dictionary<string, string>
        {
            ["RecordId"] = recordId,
            ["RR"] = rr,
            ["Type"] = type,
            ["Value"] = value,
            ["TTL"] = ttl.ToString(CultureInfo.InvariantCulture)
        };

        using var doc = await CallAsync("UpdateDomainRecord", parameters, cancellationToken).ConfigureAwait(false);
        var returnedId = GetString(doc.RootElement, "RecordId") ?? recordId;
        return new AliyunDnsRecord(returnedId, rr, type, value, null, ttl, null);
    }

    public async Task UpdateDomainRecordRemarkAsync(string recordId, string remark, CancellationToken cancellationToken = default)
    {
        var parameters = new Dictionary<string, string>
        {
            ["RecordId"] = recordId,
            ["Remark"] = remark
        };

        using var doc = await CallAsync("UpdateDomainRecordRemark", parameters, cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonDocument> CallAsync(string action, IDictionary<string, string> parameters, CancellationToken cancellationToken)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Format"] = "JSON",
            ["Version"] = ApiVersion,
            ["AccessKeyId"] = _accessKeyId,
            ["SignatureMethod"] = "HMAC-SHA1",
            ["Timestamp"] = _clock().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["SignatureVersion"] = "1.0",
            ["SignatureNonce"] = _nonce(),
            ["Action"] = action
        };

        foreach (var pair in parameters) all[pair.Key] = pair.Value;

        var canonical = AliyunRpcSigner.BuildCanonicalQuery(all);
        var signature = AliyunRpcSigner.Sign(_accessKeySecret, "GET", canonical);
        var url = $"{_endpoint.TrimEnd('/')}/?{canonical}&Signature={AliyunRpcSigner.PercentEncode(signature)}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new AliyunDnsException("InvalidResponse", $"阿里云返回了无法解析的内容（HTTP {(int)response.StatusCode}）", null, (int)response.StatusCode);
        }

        var root = document.RootElement;
        var code = GetString(root, "Code");
        if (!response.IsSuccessStatusCode || !string.IsNullOrEmpty(code))
        {
            var apiCode = code ?? $"HTTP {(int)response.StatusCode}";
            var apiMessage = GetString(root, "Message") ?? string.Empty;
            var requestId = GetString(root, "RequestId");
            document.Dispose();
            throw new AliyunDnsException(apiCode, ToFriendlyMessage(apiCode, apiMessage, (int)response.StatusCode), requestId, (int)response.StatusCode);
        }

        return document;
    }

    private static string ToFriendlyMessage(string code, string message, int httpStatus)
    {
        return code switch
        {
            "InvalidAccessKeyId.NotFound" => "AccessKey ID 不存在，请检查是否填写正确",
            "InvalidAccessKeyId.Inactive" => "AccessKey 已被禁用，请到阿里云 RAM 控制台检查",
            "SignatureDoesNotMatch" => "AccessKey Secret 不正确（签名不匹配）",
            "Forbidden.RAM" => "当前 AccessKey 没有云解析 DNS 权限，请为 RAM 用户授予 AliyunDNSFullAccess",
            "Forbidden" => "阿里云拒绝访问：请检查 RAM 权限以及域名是否属于当前账号",
            "DomainRecordDuplicate" => "已存在相同的解析记录，无需重复添加",
            "DomainRecordNotBelongToUser" => "该解析记录不属于当前阿里云账号",
            "InvalidDomainName.NoExist" => "域名不存在，或尚未托管在阿里云云解析 DNS",
            "Throttling" => "阿里云 API 调用过于频繁，请稍后再试",
            "Throttling.User" => "阿里云 API 调用过于频繁，请稍后再试",
            _ => string.IsNullOrWhiteSpace(message) ? $"{httpStatus} {code}".Trim() : $"{message}（{code}）"
        };
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    private static long? GetInt64(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n)) return n;
        if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        return null;
    }

    public void Dispose()
    {
        if (_ownsHttpClient) _httpClient.Dispose();
    }
}
