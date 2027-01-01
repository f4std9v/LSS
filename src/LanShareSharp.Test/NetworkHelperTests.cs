using System.IO;
using System.Net.Sockets;
using LanShareSharp.Services;

namespace LanShareSharp.Test;

internal static class NetworkHelperTests
{
    public static bool Run()
    {
        TestRunner.Section("network-helper");
        var before = TestRunner.Failures;

        TestRunner.Safe("friendly-start-errors", FriendlyStartErrors);
        TestRunner.Safe("free-port-excludes", FreePortExcludes);
        TestRunner.Safe("build-urls", BuildUrls);
        TestRunner.Safe("lan-addresses-filtered", LanAddressesFiltered);

        return TestRunner.Failures == before;
    }

    private static void FriendlyStartErrors()
    {
        var inUse = new IOException("Failed to bind", new SocketException((int)SocketError.AddressAlreadyInUse));
        var message = NetworkHelper.GetFriendlyStartError(inUse, 8080);
        TestRunner.Check("端口占用转换为中文提示", message.Contains("8080") && message.Contains("已被占用"), message);

        var denied = new IOException("Failed to bind", new SocketException((int)SocketError.AccessDenied));
        var deniedMessage = NetworkHelper.GetFriendlyStartError(denied, 80);
        TestRunner.Check("端口拒绝访问转换为中文提示", deniedMessage.Contains("80") && deniedMessage.Contains("无法绑定"), deniedMessage);

        var generic = NetworkHelper.GetFriendlyStartError(new InvalidOperationException("boom"), 9000);
        TestRunner.Check("其他异常保留原因", generic.Contains("启动失败") && generic.Contains("boom"), generic);
    }

    private static void FreePortExcludes()
    {
        var first = NetworkHelper.FindFreePort(20000);
        var second = NetworkHelper.FindFreePort(20000, new[] { first });

        TestRunner.Check("返回合法端口", first is >= 1024 and <= 65535, first.ToString());
        TestRunner.Check("避开已占用端口", second != first, $"{first} / {second}");
        TestRunner.Check("第二次结果仍在合法范围", second is >= 1024 and <= 65535, second.ToString());
    }

    private static void BuildUrls()
    {
        var (local, primary, urls) = NetworkHelper.BuildUrls(18080);
        TestRunner.Check("本机地址正确", local == "http://localhost:18080", local);
        TestRunner.Check("主地址带端口", primary.StartsWith("http://", StringComparison.Ordinal) && primary.EndsWith(":18080", StringComparison.Ordinal), primary);
        TestRunner.Check("地址列表包含本机地址", urls.Contains(local, StringComparison.Ordinal), urls);
        TestRunner.Check("主地址在地址列表中", primary == local || urls.Contains(primary, StringComparison.Ordinal), $"{primary} / {urls}");
    }

    private static void LanAddressesFiltered()
    {
        var addresses = NetworkHelper.GetLanAddresses();
        TestRunner.Check("局域网地址不含回环与 APIPA",
            addresses.All(ip => !ip.StartsWith("127.", StringComparison.Ordinal) && !ip.StartsWith("169.254.", StringComparison.Ordinal)),
            string.Join(",", addresses));
        TestRunner.Info($"检测到的局域网 IPv4: {(addresses.Count == 0 ? "(无)" : string.Join(", ", addresses))}");
    }
}
