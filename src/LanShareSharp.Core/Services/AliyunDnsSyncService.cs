namespace LanShareSharp.Services;

/// <summary>
/// 阿里云 DDNS 同步：获取当前公网 IP，查询域名的 A 记录并在需要时更新（无记录则新建）。
/// 仅依赖 IAliyunDnsClient 与 PublicIpService，两者都可注入以便离线测试。
/// </summary>
public sealed class AliyunDnsSyncService
{
    /// <summary>本工具新建解析记录时自动写入的备注。</summary>
    public const string DefaultRecordRemark = "From LanShareSharp";

    private readonly PublicIpService _publicIpService;
    private readonly IAliyunDnsClient _dnsClient;
    private readonly Func<IReadOnlyList<string>> _lanAddressProvider;

    public AliyunDnsSyncService(
        PublicIpService publicIpService,
        IAliyunDnsClient dnsClient,
        Func<IReadOnlyList<string>>? lanAddressProvider = null)
    {
        _publicIpService = publicIpService ?? throw new ArgumentNullException(nameof(publicIpService));
        _dnsClient = dnsClient ?? throw new ArgumentNullException(nameof(dnsClient));
        _lanAddressProvider = lanAddressProvider ?? NetworkHelper.GetLanAddresses;
    }

    /// <param name="knownIp">上一次成功同步的公网 IP；非强制模式下若公网 IP 未变化则跳过阿里云 API 调用。</param>
    /// <param name="force">true 时即使公网 IP 未变化也会核对并修正阿里云上的 A 记录。</param>
    public async Task<AliyunDnsSyncResult> SyncAsync(
        AliyunDnsSettings settings,
        string? knownIp = null,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var validationError = settings.Validate();
        if (validationError != null) throw new InvalidOperationException(validationError);

        var domain = settings.DomainName.Trim();
        var rr = settings.NormalizedPrefix();

        // 外网模式：获取公网 IP（保持现状）；内网模式：使用本机局域网 IPv4，不请求公网 IP 服务
        string ip;
        if (settings.UseLanIp)
        {
            if (!string.IsNullOrWhiteSpace(settings.LanIp))
            {
                ip = AliyunDnsSettings.NormalizeLanIp(settings.LanIp)
                    ?? throw new InvalidOperationException("内网 IP 格式不正确：" + settings.LanIp);
            }
            else
            {
                var detected = (_lanAddressProvider() ?? Array.Empty<string>())
                    .Select(address => AliyunDnsSettings.NormalizeLanIp(address))
                    .FirstOrDefault(address => address != null);
                ip = detected ?? throw new InvalidOperationException("未检测到可用的内网 IPv4 地址，请检查网络连接");
            }
        }
        else
        {
            ip = await _publicIpService.GetPublicIpAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!force && !string.IsNullOrWhiteSpace(knownIp) && string.Equals(knownIp.Trim(), ip, StringComparison.Ordinal))
        {
            return new AliyunDnsSyncResult(AliyunDnsSyncAction.Unchanged, domain, rr, ip, Array.Empty<AliyunDnsRecord>(), Skipped: true);
        }

        var records = await _dnsClient.DescribeDomainRecordsAsync(domain, "A", cancellationToken).ConfigureAwait(false);
        var matching = records
            .Where(r => string.Equals(r.Type, "A", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(NormalizeRr(r.RR), rr, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matching.Count == 0)
        {
            var created = await _dnsClient.AddDomainRecordAsync(domain, rr, ip, 600, cancellationToken).ConfigureAwait(false);

            // 新建记录后通过 UpdateDomainRecordRemark 写入备注；备注失败不影响解析记录本身
            if (!string.IsNullOrEmpty(created.RecordId))
            {
                try
                {
                    await _dnsClient.UpdateDomainRecordRemarkAsync(created.RecordId, DefaultRecordRemark, cancellationToken).ConfigureAwait(false);
                    created = created with { Remark = DefaultRecordRemark };
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    // 例如 RAM 策略未授予 alidns:UpdateDomainRecordRemark：记录已创建成功，忽略备注失败
                }
            }

            return new AliyunDnsSyncResult(AliyunDnsSyncAction.Created, domain, rr, ip, new[] { created });
        }

        var changed = new List<AliyunDnsRecord>();
        foreach (var record in matching)
        {
            if (string.Equals(record.Value?.Trim(), ip, StringComparison.Ordinal)) continue;

            var updated = await _dnsClient.UpdateDomainRecordAsync(
                record.RecordId,
                record.RR,
                "A",
                ip,
                record.Ttl > 0 ? record.Ttl : 600,
                cancellationToken).ConfigureAwait(false);
            changed.Add(updated);
        }

        if (changed.Count == 0)
            return new AliyunDnsSyncResult(AliyunDnsSyncAction.Unchanged, domain, rr, ip, matching);

        return new AliyunDnsSyncResult(AliyunDnsSyncAction.Updated, domain, rr, ip, changed);
    }

    private static string NormalizeRr(string? rr)
    {
        var value = (rr ?? string.Empty).Trim();
        return value.Length == 0 ? "@" : value;
    }
}
