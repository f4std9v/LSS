using System.IO;

namespace LanShareSharp.Test;

/// <summary>极简测试运行器：与参考项目一致，不依赖第三方测试框架，CI 直接 dotnet run。</summary>
internal static class TestRunner
{
    public static int Failures;

    public static void Section(string name) => Console.WriteLine($"\n[{name}]");

    public static void Info(string message) => Console.WriteLine($"  info  {message}");

    public static void Check(string name, bool condition, string? actual = null)
    {
        Console.WriteLine(condition
            ? $"  PASS  {name}"
            : $"  FAIL  {name}" + (actual is null ? string.Empty : $"  (实际: {actual})"));
        if (!condition) Failures++;
    }

    public static void Safe(string name, Action test)
    {
        try
        {
            test();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  FAIL  {name}: 抛异常 {ex.GetType().Name}: {ex.Message}");
            Failures++;
        }
    }

    public static async Task SafeAsync(string name, Func<Task> test)
    {
        try
        {
            await test();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  FAIL  {name}: 抛异常 {ex.GetType().Name}: {ex.Message}");
            Failures++;
        }
    }

    public static string TempDir(string prefix)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"lss-{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void Cleanup(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // 临时目录清理失败不影响测试结果
        }
    }
}
