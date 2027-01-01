using System.Text;
using LanShareSharp.Test;

// 控制台统一 UTF-8，避免中文断言在非 UTF-8 代码页下乱码
try { Console.OutputEncoding = Encoding.UTF8; } catch { }

var results = new List<(string Name, bool Ok)>
{
    ("share-config", ShareConfigTests.Run()),
    ("config-store", ConfigStoreTests.Run()),
    ("network-helper", NetworkHelperTests.Run()),
    ("web-assets", WebAssetTests.Run()),
    ("web-api", await WebApiTests.RunAsync()),
    ("desktop-services", DesktopServicesTests.Run()),
    ("aliyun-dns", AliyunDnsTests.Run()),
    ("ui-smoke", UiSmokeTests.Run())
};

var failed = results.Count(r => !r.Ok);
Console.WriteLine("\n=== 测试汇总 ===");
foreach (var (name, ok) in results)
{
    Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}  {name}");
}

Console.WriteLine(failed == 0
    ? "全部通过"
    : $"{failed} 组测试失败，共 {TestRunner.Failures} 个断言失败");

Environment.ExitCode = failed == 0 ? 0 : 1;
