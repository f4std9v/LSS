using System.Text;
using LanShareSharp.Services;

namespace LanShareSharp.Test;

internal static class WebAssetTests
{
    public static bool Run()
    {
        TestRunner.Section("web-assets");
        var before = TestRunner.Failures;

        TestRunner.Safe("embedded-assets", () =>
        {
            var html = Encoding.UTF8.GetString(WebAssets.IndexHtml);
            var css = Encoding.UTF8.GetString(WebAssets.Css);
            var js = Encoding.UTF8.GetString(WebAssets.Js);
            var svg = Encoding.UTF8.GetString(WebAssets.Favicon);

            TestRunner.Check("index.html 已内嵌且引用静态资源",
                html.Length > 1000 && html.Contains("LanShareSharp") && html.Contains("/app.css") && html.Contains("/app.js") && html.Contains("/favicon.svg"));
            TestRunner.Check("页面包含上传队列与弹窗节点",
                html.Contains("id=\"queuePanel\"") && html.Contains("id=\"modalBackdrop\"") && html.Contains("id=\"dropOverlay\""));
            TestRunner.Check("app.css 包含核心布局样式",
                css.Length > 5000 && css.Contains(".queue-panel") && css.Contains(".modal-backdrop") && css.Contains("@media"));
            TestRunner.Check("app.js 包含并发上传与接口调用",
                js.Length > 10000 && js.Contains("maxConcurrent") && js.Contains("/api/upload") && js.Contains("/api/zip") && js.Contains("/api/delete"));
            TestRunner.Check("favicon.svg 已内嵌", svg.Contains("<svg") && svg.Contains("linearGradient"));
        });

        return TestRunner.Failures == before;
    }
}
