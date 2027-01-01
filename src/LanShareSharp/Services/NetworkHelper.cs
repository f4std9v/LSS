using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace LanShareSharp.Services;

public static class NetworkHelper
{
    /// <summary>获取本机可用的局域网 IPv4 地址，物理网卡、常见私网段优先。</summary>
    public static IReadOnlyList<string> GetLanAddresses()
    {
        var results = new List<(string Ip, int Score)>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

                var props = ni.GetIPProperties();
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    if (IPAddress.IsLoopback(ua.Address)) continue;

                    var ip = ua.Address.ToString();
                    if (ip.StartsWith("169.254.", StringComparison.Ordinal)) continue; // APIPA

                    var score = 0;
                    if (ip.StartsWith("192.168.", StringComparison.Ordinal)) score += 50;
                    else if (ip.StartsWith("10.", StringComparison.Ordinal)) score += 40;
                    else if (IsPrivate172(ip)) score += 30;
                    else score += 10;

                    if (ni.NetworkInterfaceType is NetworkInterfaceType.Ethernet
                        or NetworkInterfaceType.GigabitEthernet
                        or NetworkInterfaceType.FastEthernetT
                        or NetworkInterfaceType.FastEthernetFx
                        or NetworkInterfaceType.Wireless80211)
                    {
                        score += 20;
                    }

                    var desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("vethernet") || desc.Contains("vmware")
                        || desc.Contains("virtualbox") || desc.Contains("hyper-v") || desc.Contains("wsl")
                        || desc.Contains("docker") || desc.Contains("loopback") || desc.Contains("tap")
                        || desc.Contains("tun") || desc.Contains("zerotier"))
                    {
                        score -= 25;
                    }

                    results.Add((ip, score));
                }
            }
        }
        catch
        {
            // 网络接口枚举失败时退回仅本机地址
        }

        return results
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Ip, StringComparer.Ordinal)
            .Select(x => x.Ip)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public static (string LocalUrl, string PrimaryUrl, string UrlsText) BuildUrls(int port)
    {
        var localUrl = $"http://localhost:{port}";
        var lanUrls = GetLanAddresses().Select(ip => $"http://{ip}:{port}").ToList();
        var primaryUrl = lanUrls.FirstOrDefault() ?? localUrl;

        var all = new List<string>(lanUrls.Count + 1);
        all.AddRange(lanUrls);
        all.Add(localUrl);

        return (localUrl, primaryUrl, string.Join(Environment.NewLine, all.Distinct(StringComparer.Ordinal)));
    }

    /// <summary>从 start 开始查找一个当前未被监听、且未被现有配置占用的端口。</summary>
    public static int FindFreePort(int start, IEnumerable<int>? excludePorts = null)
    {
        var used = new HashSet<int>();
        if (excludePorts != null)
        {
            foreach (var p in excludePorts) used.Add(p);
        }

        try
        {
            foreach (var ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                used.Add(ep.Port);
        }
        catch
        {
            // 忽略
        }

        var candidate = Math.Clamp(start, 1, 65535);
        for (var i = 0; i < 5000; i++)
        {
            var port = ((candidate - 1 + i) % 65000) + 1;
            if (port is >= 1024 and <= 65535 && !used.Contains(port)) return port;
        }

        return candidate;
    }

    /// <summary>把 Kestrel 启动异常转换为用户能看懂的提示。</summary>
    public static string GetFriendlyStartError(Exception ex, int port)
    {
        var chain = new List<Exception>();
        for (var e = ex; e != null; e = e.InnerException) chain.Add(e);

        if (chain.Any(e => e is SocketException se && se.SocketErrorCode == SocketError.AddressAlreadyInUse)
            || chain.Any(e => e.GetType().Name == "AddressInUseException")
            || ex.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase))
        {
            return $"端口 {port} 已被占用，请更换端口或关闭占用该端口的程序";
        }

        if (chain.Any(e => e is SocketException se && se.SocketErrorCode == SocketError.AccessDenied)
            || ex.Message.Contains("access denied", StringComparison.OrdinalIgnoreCase))
        {
            return $"端口 {port} 无法绑定（可能被系统保留或需要管理员权限），请更换端口";
        }

        var root = ex.GetBaseException();
        return $"启动失败：{root.Message}";
    }

    private static bool IsPrivate172(string ip)
    {
        var parts = ip.Split('.');
        return parts.Length == 4 && parts[0] == "172" && int.TryParse(parts[1], out var second) && second is >= 16 and <= 31;
    }
}
