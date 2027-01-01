using System.Net;
using System.Net.Http;
using System.Text;
using LanShareSharp.Services;

namespace LanShareSharp.Test;

/// <summary>阿里云 DDNS 离线测试：RPC 签名（官方示例向量）、客户端请求/分页/错误映射、公网 IP 回退、同步逻辑。</summary>
internal static class AliyunDnsTests
{
    public static bool Run()
    {
        TestRunner.Section("aliyun-dns");
        var before = TestRunner.Failures;

        TestRunner.Safe("settings-validation", SettingsValidation);
        TestRunner.Safe("rpc-signature", RpcSignature);
        TestRunner.Safe("client-describe-pagination", ClientDescribePagination);
        TestRunner.Safe("client-update-record", ClientUpdateRecord);
        TestRunner.Safe("client-add-record", ClientAddRecord);
        TestRunner.Safe("client-update-remark", ClientUpdateRemark);
        TestRunner.Safe("client-error-mapping", ClientErrorMapping);
        TestRunner.Safe("public-ip-fallback", PublicIpFallback);
        TestRunner.Safe("public-ip-all-fail", PublicIpAllFail);
        TestRunner.Safe("sync-create-update-unchanged", SyncCreateUpdateUnchanged);
        TestRunner.Safe("sync-skip-when-ip-unchanged", SyncSkipWhenIpUnchanged);
        TestRunner.Safe("sync-lan-mode", SyncLanMode);

        return TestRunner.Failures == before;
    }

    private static void SettingsValidation()
    {
        TestRunner.Check("默认主机记录为 lss", new AliyunDnsSettings().RecordPrefix == "lss" && new AliyunDnsSettings().NormalizedPrefix() == "lss", new AliyunDnsSettings().RecordPrefix);

        var settings = new AliyunDnsSettings
        {
            AccessKeyId = "ak",
            AccessKeySecret = "sk",
            DomainName = "doer.ltd",
            RecordPrefix = "www"
        };
        TestRunner.Check("完整配置通过校验", settings.Validate() == null, settings.Validate());
        TestRunner.Check("FQDN 生成正确", settings.RecordFqdn == "www.doer.ltd", settings.RecordFqdn);

        settings.RecordPrefix = "";
        TestRunner.Check("主机记录留空规范化为 @", settings.NormalizedPrefix() == "@" && settings.RecordFqdn == "doer.ltd", settings.RecordFqdn);

        settings.AccessKeyId = "";
        TestRunner.Check("缺少 AccessKey ID 报错", settings.Validate() == "请填写 AccessKey ID", settings.Validate());
        settings.AccessKeyId = "ak";
        settings.AccessKeySecret = "";
        TestRunner.Check("缺少 AccessKey Secret 报错", settings.Validate() == "请填写 AccessKey Secret", settings.Validate());
        settings.AccessKeySecret = "sk";

        settings.DomainName = "https://doer.ltd";
        TestRunner.Check("域名带协议前缀报错", settings.Validate()?.Contains("域名格式不正确") == true, settings.Validate());
        settings.DomainName = "doer.ltd";
        settings.RecordPrefix = "www bad";
        TestRunner.Check("主机记录含空格报错", settings.Validate()?.Contains("主机记录格式不正确") == true, settings.Validate());
        settings.RecordPrefix = "www";

        // 解析地址类型：默认外网；内网模式可指定合法内网 IP 或留空自动检测
        TestRunner.Check("默认使用外网解析", !settings.UseLanIp);
        settings.UseLanIp = true;
        settings.LanIp = "192.168.1.50";
        TestRunner.Check("内网模式指定合法内网 IP 通过校验", settings.Validate() == null, settings.Validate());
        settings.LanIp = "300.1.1.1";
        TestRunner.Check("内网模式非法内网 IP 报错", settings.Validate()?.Contains("内网 IP 格式不正确") == true, settings.Validate());
        settings.LanIp = "";
        TestRunner.Check("内网模式留空允许自动检测", settings.Validate() == null, settings.Validate());
        settings.UseLanIp = false;
        settings.LanIp = "not-an-ip";
        TestRunner.Check("外网模式忽略内网 IP 字段", settings.Validate() == null, settings.Validate());

        TestRunner.Check("内网 IP 规范化与过滤",
            AliyunDnsSettings.NormalizeLanIp(" 192.168.1.2 ") == "192.168.1.2"
            && AliyunDnsSettings.NormalizeLanIp("10.0.0.5") == "10.0.0.5"
            && AliyunDnsSettings.NormalizeLanIp("172.16.8.9") == "172.16.8.9"
            && AliyunDnsSettings.NormalizeLanIp("127.0.0.1") == null
            && AliyunDnsSettings.NormalizeLanIp("169.254.10.20") == null
            && AliyunDnsSettings.NormalizeLanIp("224.0.0.1") == null
            && AliyunDnsSettings.NormalizeLanIp("::1") == null
            && AliyunDnsSettings.NormalizeLanIp("not-an-ip") == null
            && AliyunDnsSettings.NormalizeLanIp("") == null);
    }

    private static void RpcSignature()
    {
        // 阿里云 RPC 签名官方示例（ECS DescribeRegions）：
        // https://help.aliyun.com/zh/sdk/product-overview/rpc-mechanism
        var parameters = new Dictionary<string, string>
        {
            ["Format"] = "XML",
            ["Version"] = "2014-05-26",
            ["Action"] = "DescribeRegions",
            ["AccessKeyId"] = "testid",
            ["SignatureMethod"] = "HMAC-SHA1",
            ["Timestamp"] = "2016-02-23T12:46:24Z",
            ["SignatureVersion"] = "1.0",
            ["SignatureNonce"] = "3ee8c1b8-83d3-44af-a94f-4e0ad82fd6cf"
        };
        var canonical = AliyunRpcSigner.BuildCanonicalQuery(parameters);
        var signature = AliyunRpcSigner.Sign("testsecret", "GET", canonical);
        TestRunner.Check("RPC 签名与阿里云官方示例一致", signature == "OLeaidS1JvxuMvnyHOwuJ+uX5qY=", signature);

        TestRunner.Check("RFC3986 百分号编码",
            AliyunRpcSigner.PercentEncode("a b*~+/中") == "a%20b%2A~%2B%2F%E4%B8%AD",
            AliyunRpcSigner.PercentEncode("a b*~+/中"));
        TestRunner.Check("空值编码为空字符串", AliyunRpcSigner.PercentEncode(null) == string.Empty);
    }

    private static void ClientDescribePagination()
    {
        var handler = new StubHandler(request =>
        {
            var query = ParseQuery(request.RequestUri!.Query);
            var page = query["PageNumber"];
            return page == "1"
                ? StubHandler.Json("""
                    {"TotalCount":2,"PageNumber":1,"PageSize":500,"DomainRecords":{"Record":[
                      {"RecordId":"111","RR":"www","Type":"A","Value":"1.1.1.1","Line":"default","TTL":600,"DomainName":"doer.ltd","Remark":"From LanShareSharp"}
                    ]},"RequestId":"req-1"}
                    """)
                : StubHandler.Json("""
                    {"TotalCount":2,"PageNumber":2,"PageSize":500,"DomainRecords":{"Record":[
                      {"RecordId":"222","RR":"@","Type":"A","Value":"2.2.2.2","Line":"default","TTL":600,"DomainName":"doer.ltd"}
                    ]},"RequestId":"req-2"}
                    """);
        });

        using var http = new HttpClient(handler);
        using var client = new AliyunDnsClient(
            "test-ak",
            "test-secret",
            http,
            clock: () => new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            nonce: () => "fixed-nonce");

        var records = client.DescribeDomainRecordsAsync("doer.ltd", "A").GetAwaiter().GetResult();

        TestRunner.Check("分页读取全部 A 记录", records.Count == 2 && handler.Requests.Count == 2, $"records={records.Count} requests={handler.Requests.Count}");
        TestRunner.Check("记录字段解析正确",
            records.Count == 2 && records[0].RecordId == "111" && records[0].RR == "www" && records[0].Value == "1.1.1.1" && records[0].Ttl == 600
            && records[0].Remark == "From LanShareSharp"
            && records[1].RecordId == "222" && records[1].RR == "@" && records[1].Value == "2.2.2.2",
            records.Count == 2 ? $"{records[0].RR}={records[0].Value}, {records[1].RR}={records[1].Value}" : "count mismatch");

        var firstUri = handler.Requests[0];
        var firstQuery = ParseQuery(firstUri.Query);
        TestRunner.Check("请求发往阿里云 DNS 官方端点", firstUri.Host == "alidns.aliyuncs.com" && firstUri.Scheme == "https", firstUri.ToString());
        TestRunner.Check("公共参数齐全",
            firstQuery.GetValueOrDefault("Format") == "JSON"
            && firstQuery.GetValueOrDefault("Version") == "2015-01-09"
            && firstQuery.GetValueOrDefault("AccessKeyId") == "test-ak"
            && firstQuery.GetValueOrDefault("Action") == "DescribeDomainRecords"
            && firstQuery.GetValueOrDefault("SignatureMethod") == "HMAC-SHA1"
            && firstQuery.GetValueOrDefault("SignatureVersion") == "1.0"
            && firstQuery.GetValueOrDefault("SignatureNonce") == "fixed-nonce"
            && firstQuery.GetValueOrDefault("Timestamp") == "2027-01-01T00:00:00Z",
            string.Join("&", firstQuery.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
        TestRunner.Check("请求包含签名且 AccessKey Secret 不出现在 URL 中",
            !string.IsNullOrWhiteSpace(firstQuery.GetValueOrDefault("Signature")) && !firstUri.Query.Contains("test-secret", StringComparison.Ordinal));
        TestRunner.Check("业务参数正确",
            firstQuery.GetValueOrDefault("DomainName") == "doer.ltd" && firstQuery.GetValueOrDefault("Type") == "A"
            && firstQuery.GetValueOrDefault("PageNumber") == "1" && firstQuery.GetValueOrDefault("PageSize") == "500");
    }

    private static void ClientUpdateRecord()
    {
        string? captured = null;
        var handler = new StubHandler(request =>
        {
            captured = request.RequestUri!.Query;
            return StubHandler.Json("{\"RecordId\":\"111\",\"RequestId\":\"req-u\"}");
        });

        using var http = new HttpClient(handler);
        using var client = new AliyunDnsClient("test-ak", "test-secret", http);
        var record = client.UpdateDomainRecordAsync("111", "www", "A", "203.0.113.9", 600).GetAwaiter().GetResult();
        var query = ParseQuery(captured ?? string.Empty);

        TestRunner.Check("更新解析返回新值", record.RecordId == "111" && record.RR == "www" && record.Value == "203.0.113.9" && record.Ttl == 600);
        TestRunner.Check("UpdateDomainRecord 参数正确",
            query.GetValueOrDefault("Action") == "UpdateDomainRecord"
            && query.GetValueOrDefault("RecordId") == "111"
            && query.GetValueOrDefault("RR") == "www"
            && query.GetValueOrDefault("Type") == "A"
            && query.GetValueOrDefault("Value") == "203.0.113.9"
            && query.GetValueOrDefault("TTL") == "600"
            && !string.IsNullOrWhiteSpace(query.GetValueOrDefault("Signature")),
            captured);
    }

    private static void ClientAddRecord()
    {
        string? captured = null;
        var handler = new StubHandler(request =>
        {
            captured = request.RequestUri!.Query;
            return StubHandler.Json("{\"RecordId\":\"900\",\"RequestId\":\"req-a\"}");
        });

        using var http = new HttpClient(handler);
        using var client = new AliyunDnsClient("test-ak", "test-secret", http);
        var record = client.AddDomainRecordAsync("doer.ltd", "download", "198.51.100.7", 600).GetAwaiter().GetResult();
        var query = ParseQuery(captured ?? string.Empty);

        TestRunner.Check("新增解析返回 RecordId", record.RecordId == "900" && record.RR == "download" && record.Value == "198.51.100.7");
        TestRunner.Check("AddDomainRecord 参数正确",
            query.GetValueOrDefault("Action") == "AddDomainRecord"
            && query.GetValueOrDefault("DomainName") == "doer.ltd"
            && query.GetValueOrDefault("RR") == "download"
            && query.GetValueOrDefault("Type") == "A"
            && query.GetValueOrDefault("Value") == "198.51.100.7"
            && query.GetValueOrDefault("TTL") == "600",
            captured);
    }

    private static void ClientUpdateRemark()
    {
        string? captured = null;
        var handler = new StubHandler(request =>
        {
            captured = request.RequestUri!.Query;
            return StubHandler.Json("{\"RequestId\":\"req-remark\"}");
        });

        using var http = new HttpClient(handler);
        using var client = new AliyunDnsClient("test-ak", "test-secret", http);
        client.UpdateDomainRecordRemarkAsync("900", AliyunDnsSyncService.DefaultRecordRemark).GetAwaiter().GetResult();
        var query = ParseQuery(captured ?? string.Empty);

        TestRunner.Check("UpdateDomainRecordRemark 参数正确",
            query.GetValueOrDefault("Action") == "UpdateDomainRecordRemark"
            && query.GetValueOrDefault("RecordId") == "900"
            && query.GetValueOrDefault("Remark") == "From LanShareSharp"
            && !string.IsNullOrWhiteSpace(query.GetValueOrDefault("Signature")),
            captured);
    }

    private static void ClientErrorMapping()
    {
        var cases = new (string Code, string Expect)[]
        {
            ("InvalidAccessKeyId.NotFound", "AccessKey ID 不存在"),
            ("SignatureDoesNotMatch", "AccessKey Secret 不正确"),
            ("Forbidden.RAM", "没有云解析 DNS 权限")
        };

        foreach (var (code, expect) in cases)
        {
            var handler = new StubHandler(_ => StubHandler.Json(
                $"{{\"Code\":\"{code}\",\"Message\":\"raw message\",\"RequestId\":\"req-err\"}}",
                HttpStatusCode.BadRequest));
            using var http = new HttpClient(handler);
            using var client = new AliyunDnsClient("test-ak", "test-secret", http);

            try
            {
                client.DescribeDomainRecordsAsync("doer.ltd", "A").GetAwaiter().GetResult();
                TestRunner.Check($"阿里云错误 {code} 抛出异常", false, "未抛出异常");
            }
            catch (AliyunDnsException ex)
            {
                TestRunner.Check($"阿里云错误 {code} 映射为中文提示",
                    ex.Code == code && ex.Message.Contains(expect) && ex.RequestId == "req-err", $"{ex.Code}: {ex.Message}");
            }
        }
    }

    private static void PublicIpFallback()
    {
        var handler = new StubHandler(request =>
        {
            var host = request.RequestUri!.Host;
            return host switch
            {
                "4.ipw.cn" => StubHandler.Text("unavailable", HttpStatusCode.ServiceUnavailable),
                "api.ipify.org" => StubHandler.Text("not-an-ip"),
                "ifconfig.me" => StubHandler.Text("203.0.113.7\n"),
                _ => StubHandler.Text("198.51.100.1")
            };
        });

        using var http = new HttpClient(handler);
        var service = new PublicIpService(http, new[] { "https://4.ipw.cn", "https://api.ipify.org", "https://ifconfig.me/ip", "https://icanhazip.com" });
        var ip = service.GetPublicIpAsync().GetAwaiter().GetResult();

        TestRunner.Check("公网 IP 服务按顺序回退并返回第一个合法 IPv4", ip == "203.0.113.7", ip);
        TestRunner.Check("回退到第三个服务后停止请求", handler.Requests.Count == 3, handler.Requests.Count.ToString());

        var textHandler = new StubHandler(_ => StubHandler.Text("当前 IP：198.51.100.42 来自于：中国"));
        using var http2 = new HttpClient(textHandler);
        var service2 = new PublicIpService(http2, new[] { "https://myip.ipip.net" });
        TestRunner.Check("从带说明文字的回显中提取 IPv4", service2.GetPublicIpAsync().GetAwaiter().GetResult() == "198.51.100.42");
    }

    private static void PublicIpAllFail()
    {
        var handler = new StubHandler(_ => StubHandler.Text("oops", HttpStatusCode.InternalServerError));
        using var http = new HttpClient(handler);
        var service = new PublicIpService(http, new[] { "https://a.test", "https://b.test" });

        try
        {
            service.GetPublicIpAsync().GetAwaiter().GetResult();
            TestRunner.Check("所有公网 IP 服务失败时抛出异常", false, "未抛出异常");
        }
        catch (InvalidOperationException ex)
        {
            TestRunner.Check("公网 IP 全部失败给出中文错误", ex.Message.Contains("获取公网 IP 失败") && ex.Message.Contains("a.test") && ex.Message.Contains("b.test"), ex.Message);
        }
    }

    private static void SyncCreateUpdateUnchanged()
    {
        // 1) 无匹配记录 -> 新建
        {
            using var ctx = new SyncContext("203.0.113.8");
            ctx.Client.Records.Add(new AliyunDnsRecord("1", "www", "A", "1.1.1.1", "default", 600, "doer.ltd"));
            var settings = ctx.Settings("download", "");
            var result = ctx.Service.SyncAsync(settings, force: true).GetAwaiter().GetResult();
            TestRunner.Check("无匹配 A 记录时新建解析",
                result.Action == AliyunDnsSyncAction.Created && result.RecordFqdn == "download.doer.ltd" && result.Ip == "203.0.113.8"
                && ctx.Client.AddCalls == 1 && ctx.Client.LastAddedRr == "download" && ctx.Client.LastAddedValue == "203.0.113.8" && ctx.Client.UpdateCalls == 0,
                $"{result.Action} add={ctx.Client.AddCalls} rr={ctx.Client.LastAddedRr}");
            TestRunner.Check("新建记录后自动写入备注 From LanShareSharp",
                ctx.Client.RemarkCalls == 1 && ctx.Client.LastRemarkRecordId == "900" && ctx.Client.LastRemark == "From LanShareSharp"
                && result.Records.Count == 1 && result.Records[0].Remark == "From LanShareSharp",
                $"remarkCalls={ctx.Client.RemarkCalls} recordId={ctx.Client.LastRemarkRecordId} remark={ctx.Client.LastRemark} result={result.Records.FirstOrDefault()?.Remark}");
        }

        // 1b) 备注写入失败（如缺少 UpdateDomainRecordRemark 权限）不影响记录创建
        {
            using var ctx = new SyncContext("203.0.113.8");
            ctx.Client.ThrowOnRemark = true;
            var settings = ctx.Settings("download", "");
            var result = ctx.Service.SyncAsync(settings, force: true).GetAwaiter().GetResult();
            TestRunner.Check("备注写入失败不影响解析记录创建",
                result.Action == AliyunDnsSyncAction.Created && ctx.Client.AddCalls == 1 && ctx.Client.RemarkCalls == 1
                && ctx.Client.LastRemark == "From LanShareSharp" && result.Records.Count == 1 && result.Records[0].Remark == null,
                $"action={result.Action} add={ctx.Client.AddCalls} remarkCalls={ctx.Client.RemarkCalls} remark={(result.Records.Count > 0 ? result.Records[0].Remark : "no-record")}");
        }

        // 2) 已有记录且 IP 不同 -> 更新
        {
            using var ctx = new SyncContext("203.0.113.8");
            ctx.Client.Records.Add(new AliyunDnsRecord("111", "www", "A", "1.1.1.1", "default", 600, "doer.ltd"));
            var settings = ctx.Settings("www", "");
            var result = ctx.Service.SyncAsync(settings, force: true).GetAwaiter().GetResult();
            TestRunner.Check("已有 A 记录且 IP 变化时更新原记录",
                result.Action == AliyunDnsSyncAction.Updated && result.RecordFqdn == "www.doer.ltd"
                && ctx.Client.UpdateCalls == 1 && ctx.Client.LastUpdatedId == "111" && ctx.Client.LastUpdatedRr == "www"
                && ctx.Client.LastUpdatedValue == "203.0.113.8" && ctx.Client.LastUpdatedTtl == 600 && ctx.Client.AddCalls == 0,
                $"{result.Action} update={ctx.Client.UpdateCalls} id={ctx.Client.LastUpdatedId}");
            TestRunner.Check("更新已有记录时不改写其备注", ctx.Client.RemarkCalls == 0, ctx.Client.RemarkCalls.ToString());
        }

        // 3) 根域名 @ 已有记录且 IP 相同 -> 不变
        {
            using var ctx = new SyncContext("203.0.113.8");
            ctx.Client.Records.Add(new AliyunDnsRecord("222", "@", "A", "203.0.113.8", "default", 600, "doer.ltd"));
            var settings = ctx.Settings("", "");
            var result = ctx.Service.SyncAsync(settings, force: true).GetAwaiter().GetResult();
            TestRunner.Check("根域名 @ 对应记录已是最新时不更新",
                result.Action == AliyunDnsSyncAction.Unchanged && !result.Skipped && result.RecordFqdn == "doer.ltd"
                && ctx.Client.UpdateCalls == 0 && ctx.Client.AddCalls == 0,
                $"{result.Action} skipped={result.Skipped} updates={ctx.Client.UpdateCalls}");
        }

        // 4) 配置不完整 -> 在发请求前抛错
        {
            using var ctx = new SyncContext("203.0.113.8");
            var settings = ctx.Settings("www", "");
            settings.AccessKeyId = "";
            try
            {
                ctx.Service.SyncAsync(settings, force: true).GetAwaiter().GetResult();
                TestRunner.Check("配置不完整时拒绝同步", false, "未抛出异常");
            }
            catch (InvalidOperationException ex)
            {
                TestRunner.Check("配置不完整时在调用 API 前抛错",
                    ex.Message.Contains("AccessKey ID") && ctx.Client.DescribeCalls == 0 && ctx.HttpHandler.Requests.Count == 0, ex.Message);
            }
        }
    }

    private static void SyncSkipWhenIpUnchanged()
    {
        using var ctx = new SyncContext("203.0.113.8");
        ctx.Client.Records.Add(new AliyunDnsRecord("111", "www", "A", "1.1.1.1", "default", 600, "doer.ltd"));
        var settings = ctx.Settings("www", "");

        var first = ctx.Service.SyncAsync(settings, knownIp: "203.0.113.8", force: false).GetAwaiter().GetResult();
        TestRunner.Check("公网 IP 未变化时跳过阿里云 API（仅请求公网 IP）",
            first.Action == AliyunDnsSyncAction.Unchanged && first.Skipped
            && ctx.Client.DescribeCalls == 0 && ctx.Client.UpdateCalls == 0 && ctx.HttpHandler.Requests.Count == 1,
            $"action={first.Action} skipped={first.Skipped} describe={ctx.Client.DescribeCalls} http={ctx.HttpHandler.Requests.Count}");

        var second = ctx.Service.SyncAsync(settings, knownIp: "1.2.3.4", force: false).GetAwaiter().GetResult();
        TestRunner.Check("公网 IP 变化时执行核对与更新",
            second.Action == AliyunDnsSyncAction.Updated && !second.Skipped && ctx.Client.DescribeCalls == 1 && ctx.Client.UpdateCalls == 1,
            $"action={second.Action} describe={ctx.Client.DescribeCalls} update={ctx.Client.UpdateCalls}");
    }

    private static void SyncLanMode()
    {
        // 1) 内网模式：使用指定内网 IP 更新记录，不调用公网 IP 服务
        {
            using var ctx = new SyncContext("203.0.113.8");
            ctx.Client.Records.Add(new AliyunDnsRecord("111", "www", "A", "1.1.1.1", "default", 600, "doer.ltd"));
            var settings = ctx.Settings("www", "");
            settings.UseLanIp = true;
            settings.LanIp = "192.168.1.50";
            var result = ctx.Service.SyncAsync(settings, knownIp: "203.0.113.8", force: true).GetAwaiter().GetResult();
            TestRunner.Check("内网模式把 A 记录更新为所选内网 IP",
                result.Action == AliyunDnsSyncAction.Updated && result.Ip == "192.168.1.50"
                && ctx.Client.UpdateCalls == 1 && ctx.Client.LastUpdatedValue == "192.168.1.50",
                $"{result.Action} ip={result.Ip} updated={ctx.Client.LastUpdatedValue}");
            TestRunner.Check("内网模式不请求公网 IP 服务", ctx.HttpHandler.Requests.Count == 0, ctx.HttpHandler.Requests.Count.ToString());
        }

        // 2) 内网模式留空：自动选择第一个合法内网地址（跳过 APIPA）
        {
            using var ctx = new SyncContext("203.0.113.8", new[] { "169.254.10.20", "192.168.50.10" });
            var settings = ctx.Settings("download", "");
            settings.UseLanIp = true;
            settings.LanIp = "";
            var result = ctx.Service.SyncAsync(settings, force: true).GetAwaiter().GetResult();
            TestRunner.Check("内网模式留空时自动检测可用内网 IP 并新建记录",
                result.Action == AliyunDnsSyncAction.Created && result.Ip == "192.168.50.10"
                && ctx.Client.AddCalls == 1 && ctx.Client.LastAddedValue == "192.168.50.10"
                && ctx.HttpHandler.Requests.Count == 0,
                $"action={result.Action} ip={result.Ip} added={ctx.Client.LastAddedValue} http={ctx.HttpHandler.Requests.Count}");
        }

        // 3) 内网模式但没有任何可用内网 IP -> 给出明确错误且不调用 API
        {
            using var ctx = new SyncContext("203.0.113.8", Array.Empty<string>());
            var settings = ctx.Settings("www", "");
            settings.UseLanIp = true;
            settings.LanIp = "";
            try
            {
                ctx.Service.SyncAsync(settings, force: true).GetAwaiter().GetResult();
                TestRunner.Check("无可用内网 IP 时抛出错误", false, "未抛出异常");
            }
            catch (InvalidOperationException ex)
            {
                TestRunner.Check("无可用内网 IP 时给出明确中文错误",
                    ex.Message.Contains("未检测到可用的内网 IPv4") && ctx.Client.DescribeCalls == 0 && ctx.HttpHandler.Requests.Count == 0,
                    ex.Message);
            }
        }

        // 4) 内网模式指定的 IP 非法 -> 在发请求前拒绝
        {
            using var ctx = new SyncContext("203.0.113.8");
            var settings = ctx.Settings("www", "");
            settings.UseLanIp = true;
            settings.LanIp = "not-an-ip";
            TestRunner.Check("内网模式非法 IP 校验失败", settings.Validate()?.Contains("内网 IP 格式不正确") == true, settings.Validate());
            try
            {
                ctx.Service.SyncAsync(settings, force: true).GetAwaiter().GetResult();
                TestRunner.Check("内网模式非法 IP 拒绝同步", false, "未抛出异常");
            }
            catch (InvalidOperationException ex)
            {
                TestRunner.Check("内网模式非法 IP 在发请求前抛错", ex.Message.Contains("内网 IP 格式不正确") && ctx.Client.DescribeCalls == 0 && ctx.HttpHandler.Requests.Count == 0, ex.Message);
            }
        }

        // 5) 内网模式已知 IP 未变化时跳过 API
        {
            using var ctx = new SyncContext("203.0.113.8");
            ctx.Client.Records.Add(new AliyunDnsRecord("111", "www", "A", "192.168.1.50", "default", 600, "doer.ltd"));
            var settings = ctx.Settings("www", "");
            settings.UseLanIp = true;
            settings.LanIp = "192.168.1.50";
            var result = ctx.Service.SyncAsync(settings, knownIp: "192.168.1.50", force: false).GetAwaiter().GetResult();
            TestRunner.Check("内网 IP 未变化时跳过阿里云 API",
                result.Action == AliyunDnsSyncAction.Unchanged && result.Skipped && ctx.Client.DescribeCalls == 0 && ctx.HttpHandler.Requests.Count == 0,
                $"action={result.Action} skipped={result.Skipped} describe={ctx.Client.DescribeCalls} http={ctx.HttpHandler.Requests.Count}");
        }
    }

    // ---------- 测试辅助 ----------

    private sealed class SyncContext : IDisposable
    {
        private readonly HttpClient _http;
        private readonly PublicIpService _publicIp;

        public StubHandler HttpHandler { get; }
        public FakeDnsClient Client { get; } = new();
        public AliyunDnsSyncService Service { get; }

        public SyncContext(string publicIp, string[]? lanAddresses = null)
        {
            HttpHandler = new StubHandler(_ => StubHandler.Text(publicIp));
            _http = new HttpClient(HttpHandler);
            _publicIp = new PublicIpService(_http, new[] { "https://ip.test" });
            Service = new AliyunDnsSyncService(_publicIp, Client, lanAddresses == null ? null : () => lanAddresses);
        }

        public AliyunDnsSettings Settings(string prefix, string _) => new()
        {
            AccessKeyId = "ak",
            AccessKeySecret = "sk",
            DomainName = "doer.ltd",
            RecordPrefix = prefix
        };

        public void Dispose() => _http.Dispose();
    }

    private sealed class FakeDnsClient : IAliyunDnsClient
    {
        public List<AliyunDnsRecord> Records { get; } = new();
        public int DescribeCalls { get; private set; }
        public int AddCalls { get; private set; }
        public int UpdateCalls { get; private set; }
        public int RemarkCalls { get; private set; }
        public bool ThrowOnRemark { get; set; }
        public string? LastRemarkRecordId { get; private set; }
        public string? LastRemark { get; private set; }
        public string? LastAddedRr { get; private set; }
        public string? LastAddedValue { get; private set; }
        public string? LastUpdatedId { get; private set; }
        public string? LastUpdatedRr { get; private set; }
        public string? LastUpdatedValue { get; private set; }
        public long LastUpdatedTtl { get; private set; }

        public Task<IReadOnlyList<AliyunDnsRecord>> DescribeDomainRecordsAsync(string domainName, string? type = "A", CancellationToken cancellationToken = default)
        {
            DescribeCalls++;
            IReadOnlyList<AliyunDnsRecord> list = Records
                .Where(r => type == null || string.Equals(r.Type, type, StringComparison.OrdinalIgnoreCase))
                .ToList();
            return Task.FromResult(list);
        }

        public Task<AliyunDnsRecord> AddDomainRecordAsync(string domainName, string rr, string value, long ttl = 600, CancellationToken cancellationToken = default)
        {
            AddCalls++;
            LastAddedRr = rr;
            LastAddedValue = value;
            return Task.FromResult(new AliyunDnsRecord("900", rr, "A", value, "default", ttl, domainName));
        }

        public Task<AliyunDnsRecord> UpdateDomainRecordAsync(string recordId, string rr, string type, string value, long ttl = 600, CancellationToken cancellationToken = default)
        {
            UpdateCalls++;
            LastUpdatedId = recordId;
            LastUpdatedRr = rr;
            LastUpdatedValue = value;
            LastUpdatedTtl = ttl;
            return Task.FromResult(new AliyunDnsRecord(recordId, rr, type, value, null, ttl, null));
        }

        public Task UpdateDomainRecordRemarkAsync(string recordId, string remark, CancellationToken cancellationToken = default)
        {
            RemarkCalls++;
            LastRemarkRecordId = recordId;
            LastRemark = remark;
            if (ThrowOnRemark) throw new AliyunDnsException("Forbidden.RAM", "当前 AccessKey 没有云解析 DNS 权限");
            return Task.CompletedTask;
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public List<Uri> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(_responder(request));
        }

        public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
            => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public static HttpResponseMessage Text(string text, HttpStatusCode status = HttpStatusCode.OK)
            => new(status) { Content = new StringContent(text, Encoding.UTF8, "text/plain") };
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var q = query.TrimStart('?');
        if (q.Length == 0) return result;

        foreach (var part in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = part.IndexOf('=');
            var key = idx >= 0 ? part[..idx] : part;
            var value = idx >= 0 ? part[(idx + 1)..] : string.Empty;
            result[Uri.UnescapeDataString(key.Replace("+", " "))] = Uri.UnescapeDataString(value.Replace("+", " "));
        }
        return result;
    }
}
