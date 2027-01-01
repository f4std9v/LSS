using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using LanShareSharp.Models;
using LanShareSharp.Services;

namespace LanShareSharp.Test;

/// <summary>
/// 端到端 HTTP 测试：在回环地址启动真实 ShareServer（Kestrel），覆盖浏览、上传、下载、Range、
/// 预览、ZIP、新建/删除、只读共享、路径穿越与中断清理。
/// </summary>
internal static class WebApiTests
{
    private const string UiHeader = "X-LSS-Request";

    public static async Task<bool> RunAsync()
    {
        TestRunner.Section("web-api");
        var before = TestRunner.Failures;

        var baseDir = TestRunner.TempDir("webapi");
        var root = Path.Combine(baseDir, "root");
        var roRoot = Path.Combine(baseDir, "readonly");

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(roRoot);
        Directory.CreateDirectory(Path.Combine(root, "Photos"));
        Directory.CreateDirectory(Path.Combine(root, "Documents"));
        File.WriteAllText(Path.Combine(root, "readme.txt"), "欢迎使用 LanShareSharp！\n这是共享目录。\n", new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(root, "Photos", "设计稿.png"), new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4 });
        File.WriteAllText(Path.Combine(root, "Documents", "会议记录.md"), "# 会议记录\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(root, "Documents", "预算.txt"), "预算 100\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(root, "evil.html"), "<!doctype html><script>alert(1)</script>", new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(root, ".lss-upload-secret.tmp"), new byte[] { 1, 2, 3 });

        File.WriteAllText(Path.Combine(roRoot, "只读说明.txt"), "只读文件，不可修改。\n", new UTF8Encoding(false));
        Directory.CreateDirectory(Path.Combine(roRoot, "只读资料"));
        File.WriteAllText(Path.Combine(roRoot, "只读资料", "说明.txt"), "readonly\n", new UTF8Encoding(false));

        var port1 = NetworkHelper.FindFreePort(21000);
        var port2 = NetworkHelper.FindFreePort(21000, new[] { port1 });

        var writable = new ShareConfig { Name = "测试共享", Port = port1, RootPath = root, AllowWrite = true, Enabled = true };
        var readOnly = new ShareConfig { Name = "只读测试", Port = port2, RootPath = roRoot, AllowWrite = false, Enabled = true };

        IShareHost? server1 = null;
        IShareHost? server2 = null;
        IShareHostFactory factory = new ShareServerFactory();
        using var api = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port1}"), Timeout = TimeSpan.FromSeconds(30) };
        using var roApi = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port2}"), Timeout = TimeSpan.FromSeconds(30) };

        try
        {
            // 通过 IShareHostFactory 抽象启动，WPF 与 CLI 走同一条路径
            server1 = await factory.StartAsync(writable);
            server2 = await factory.StartAsync(readOnly);
            TestRunner.Check("两个共享可通过 IShareHostFactory 在不同端口同时启动",
                server1.Port == port1 && server2.Port == port2 && server1 is ShareServer);

            await TestRunner.SafeAsync("info-and-assets", () => InfoAndAssetsAsync(api, roApi));
            await TestRunner.SafeAsync("listing", () => ListingAsync(api));
            await TestRunner.SafeAsync("upload-basics", () => UploadBasicsAsync(api, roApi, root));
            await TestRunner.SafeAsync("upload-validation", () => UploadValidationAsync(api, root));
            await TestRunner.SafeAsync("mkdir", () => MkdirAsync(api, roApi, root));
            await TestRunner.SafeAsync("concurrent-uploads", () => ConcurrentUploadsAsync(api, root));
            await TestRunner.SafeAsync("aborted-upload-cleanup", () => AbortedUploadAsync(api, root));
            await TestRunner.SafeAsync("downloads-and-ranges", () => DownloadsAndRangesAsync(api, root));
            await TestRunner.SafeAsync("preview-security", () => PreviewSecurityAsync(api, root));
            await TestRunner.SafeAsync("zip-downloads", () => ZipDownloadsAsync(api, root));
            await TestRunner.SafeAsync("traversal", () => TraversalAsync(api));
            await TestRunner.SafeAsync("delete", () => DeleteAsync(api, roApi, root));
            await TestRunner.SafeAsync("readonly-share", () => ReadOnlyShareAsync(roApi));

            // 生命周期：释放后端口不再监听，并且可以立即在同一端口重新启动
            await server1.DisposeAsync();
            server1 = null;

            TestRunner.Check("释放后端口不再监听", !await CanConnectAsync(port1));

            var restarted = await factory.StartAsync(writable);
            try
            {
                using var probe = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port1}"), Timeout = TimeSpan.FromSeconds(10) };
                var (status, body) = await GetTextAsync(probe, "/api/info");
                TestRunner.Check("同一端口可重新启动共享", status == HttpStatusCode.OK && body.Contains("测试共享"), $"{(int)status} {body}");
            }
            finally
            {
                await restarted.DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            TestRunner.Check("web-api 测试执行", false, $"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (server1 != null) await server1.DisposeAsync();
            if (server2 != null) await server2.DisposeAsync();
            TestRunner.Cleanup(baseDir);
        }

        return TestRunner.Failures == before;
    }

    // ---------- 测试分组 ----------

    private static async Task InfoAndAssetsAsync(HttpClient api, HttpClient roApi)
    {
        var (status, body) = await GetTextAsync(api, "/api/info");
        TestRunner.Check("GET /api/info 返回可写共享信息与当前版本",
            status == HttpStatusCode.OK && JsonString(body, "name") == "测试共享" && JsonBool(body, "allowWrite") == true && JsonString(body, "version") == AppVersion.Current, body);

        var (roStatus, roBody) = await GetTextAsync(roApi, "/api/info");
        TestRunner.Check("只读共享 /api/info allowWrite=false",
            roStatus == HttpStatusCode.OK && JsonBool(roBody, "allowWrite") == false, roBody);

        var (htmlStatus, html) = await GetTextAsync(api, "/");
        TestRunner.Check("GET / 返回内嵌网页", htmlStatus == HttpStatusCode.OK && html.Contains("LanShareSharp") && html.Contains("传输队列"));
        TestRunner.Check("网页引用内嵌静态资源", html.Contains("/app.css") && html.Contains("/app.js") && html.Contains("/favicon.svg"));

        var (cssStatus, css) = await GetTextAsync(api, "/app.css");
        TestRunner.Check("GET /app.css", cssStatus == HttpStatusCode.OK && css.Contains(".queue-panel"));

        var (jsStatus, js) = await GetTextAsync(api, "/app.js");
        TestRunner.Check("GET /app.js", jsStatus == HttpStatusCode.OK && js.Contains("maxConcurrent") && js.Contains("/api/upload"));

        var (favStatus, fav) = await GetTextAsync(api, "/favicon.svg");
        TestRunner.Check("GET /favicon.svg", favStatus == HttpStatusCode.OK && fav.Contains("<svg"));
    }

    private static async Task ListingAsync(HttpClient api)
    {
        var (status, body) = await GetTextAsync(api, "/api/list");
        var names = ListNames(body);
        TestRunner.Check("根目录列表返回 200", status == HttpStatusCode.OK, $"{(int)status} {body}");
        TestRunner.Check("根目录包含文件夹与文件",
            names.Contains("Photos") && names.Contains("Documents") && names.Contains("readme.txt") && names.Contains("evil.html"),
            string.Join(",", names));
        TestRunner.Check("上传临时文件不出现在列表中", !names.Contains(".lss-upload-secret.tmp"), string.Join(",", names));
        TestRunner.Check("根目录响应 path 为空且 name 为共享名",
            JsonString(body, "path") == string.Empty && JsonString(body, "name") == "测试共享", body);

        var (subStatus, subBody) = await GetTextAsync(api, "/api/list?path=Photos");
        var subNames = ListNames(subBody);
        TestRunner.Check("子目录列表正确", subStatus == HttpStatusCode.OK && subNames.Count == 1 && subNames[0] == "设计稿.png",
            $"{subStatus} [{string.Join(",", subNames)}]");
        TestRunner.Check("子目录 path/name 正确", JsonString(subBody, "path") == "Photos" && JsonString(subBody, "name") == "Photos", subBody);

        var (missingStatus, _) = await GetTextAsync(api, "/api/list?path=NoSuchFolder");
        TestRunner.Check("不存在的目录返回 404", missingStatus == HttpStatusCode.NotFound, ((int)missingStatus).ToString());

        var (fileAsDirStatus, _) = await GetTextAsync(api, "/api/list?path=readme.txt");
        TestRunner.Check("把文件当目录列出返回 404", fileAsDirStatus == HttpStatusCode.NotFound, ((int)fileAsDirStatus).ToString());
    }

    private static async Task UploadBasicsAsync(HttpClient api, HttpClient roApi, string root)
    {
        var hello1 = Encoding.UTF8.GetBytes("hello v1\n");
        var hello2 = Encoding.UTF8.GetBytes("hello duplicate\n");
        var hello3 = Encoding.UTF8.GetBytes("hello overwritten\n");

        var (s1, b1) = await UploadAsync(api, "", "hello.txt", hello1);
        TestRunner.Check("上传新文件保留原文件名",
            s1 == HttpStatusCode.Created && JsonString(b1, "name") == "hello.txt" && JsonBool(b1, "renamed") == false, b1);
        TestRunner.Check("上传内容写入磁盘", File.Exists(Path.Combine(root, "hello.txt")) && File.ReadAllBytes(Path.Combine(root, "hello.txt")).SequenceEqual(hello1));

        var (s2, b2) = await UploadAsync(api, "", "hello.txt", hello2);
        TestRunner.Check("同名上传默认自动重命名",
            s2 == HttpStatusCode.Created && JsonString(b2, "name") == "hello (1).txt" && JsonBool(b2, "renamed") == true, b2);
        TestRunner.Check("重命名文件内容正确", File.ReadAllBytes(Path.Combine(root, "hello (1).txt")).SequenceEqual(hello2));
        TestRunner.Check("重命名不覆盖原文件", File.ReadAllBytes(Path.Combine(root, "hello.txt")).SequenceEqual(hello1));

        var (s3, b3) = await UploadAsync(api, "", "hello.txt", hello3, overwrite: true);
        TestRunner.Check("overwrite=true 覆盖原文件",
            s3 == HttpStatusCode.Created && JsonString(b3, "name") == "hello.txt" && JsonBool(b3, "renamed") == false, b3);
        TestRunner.Check("覆盖后的内容正确", File.ReadAllBytes(Path.Combine(root, "hello.txt")).SequenceEqual(hello3));

        var chinese = Encoding.UTF8.GetBytes("中文文件名\n");
        var (s4, b4) = await UploadAsync(api, "", "测试 文件 #1.txt", chinese);
        TestRunner.Check("中文/空格/# 文件名上传成功",
            s4 == HttpStatusCode.Created && JsonString(b4, "name") == "测试 文件 #1.txt", b4);
        TestRunner.Check("中文文件名内容正确", File.Exists(Path.Combine(root, "测试 文件 #1.txt")));

        var (s5, b5) = await UploadAsync(api, "", "empty.txt", Array.Empty<byte>());
        TestRunner.Check("空文件上传成功",
            s5 == HttpStatusCode.Created && JsonString(b5, "name") == "empty.txt" && JsonInt(b5, "size") == 0, b5);
        TestRunner.Check("空文件长度确实为 0", File.Exists(Path.Combine(root, "empty.txt")) && new FileInfo(Path.Combine(root, "empty.txt")).Length == 0);

        var (s6, _) = await UploadAsync(api, "", "noheader.txt", hello1, withHeader: false);
        TestRunner.Check("缺少 X-LSS-Request 头的上传返回 403", s6 == HttpStatusCode.Forbidden && !File.Exists(Path.Combine(root, "noheader.txt")), ((int)s6).ToString());

        var (s7, _) = await UploadAsync(roApi, "", "ro.txt", hello1);
        TestRunner.Check("只读共享上传返回 403", s7 == HttpStatusCode.Forbidden && !File.Exists(Path.Combine(Path.GetDirectoryName(root)!, "readonly", "ro.txt")), ((int)s7).ToString());

        var (s8, _) = await UploadAsync(api, "", "Photos", hello1, overwrite: true);
        TestRunner.Check("覆盖目标为同名文件夹时返回 409", s8 == HttpStatusCode.Conflict && Directory.Exists(Path.Combine(root, "Photos")), ((int)s8).ToString());

        var (s9, b9) = await UploadAsync(api, "", "Documents", hello1, overwrite: false);
        TestRunner.Check("与文件夹同名时自动编号为新文件",
            s9 == HttpStatusCode.Created && JsonString(b9, "name") == "Documents (1)" && File.Exists(Path.Combine(root, "Documents (1)")), b9);
    }

    private static async Task UploadValidationAsync(HttpClient api, string root)
    {
        var data = Encoding.UTF8.GetBytes("x");

        string[] invalidNames = { "..", ".", "CON", "con.txt", "NUL", "COM1", "evil.txt:ads", "sub/file.txt", "a.", "a ", "", "a<b>.txt" };
        foreach (var name in invalidNames)
        {
            var (status, body) = await UploadAsync(api, "", name, data);
            TestRunner.Check($"非法上传名被拒绝: [{(name.Length == 0 ? "空" : name)}]", status == HttpStatusCode.BadRequest, $"{(int)status} {body}");
        }

        var (dirStatus, _) = await UploadAsync(api, "..", "x.txt", data);
        TestRunner.Check("上传到穿越目录返回 400", dirStatus == HttpStatusCode.BadRequest, ((int)dirStatus).ToString());

        var (missingStatus, _) = await UploadAsync(api, "NoSuchDir", "x.txt", data);
        TestRunner.Check("上传到不存在目录返回 404", missingStatus == HttpStatusCode.NotFound, ((int)missingStatus).ToString());

        var tempFiles = Directory.EnumerateFiles(root, ".lss-upload-*.tmp", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != ".lss-upload-secret.tmp")
            .ToList();
        TestRunner.Check("失败上传不残留临时文件", tempFiles.Count == 0, string.Join(",", tempFiles));
    }

    private static async Task MkdirAsync(HttpClient api, HttpClient roApi, string root)
    {
        var (s1, b1) = await PostJsonAsync(api, "/api/mkdir", new { path = "", name = "新文件夹" });
        TestRunner.Check("新建文件夹成功", s1 == HttpStatusCode.Created && JsonString(b1, "name") == "新文件夹" && Directory.Exists(Path.Combine(root, "新文件夹")), b1);

        var (s2, _) = await PostJsonAsync(api, "/api/mkdir", new { path = "", name = "新文件夹" });
        TestRunner.Check("新建同名文件夹返回 409", s2 == HttpStatusCode.Conflict, ((int)s2).ToString());

        foreach (var name in new[] { "CON", "..", "a/b", "trail." })
        {
            var (status, body) = await PostJsonAsync(api, "/api/mkdir", new { path = "", name });
            TestRunner.Check($"非法文件夹名被拒绝: {name}", status == HttpStatusCode.BadRequest, $"{(int)status} {body}");
        }

        var (traversal, _) = await PostJsonAsync(api, "/api/mkdir", new { path = "..", name = "x" });
        TestRunner.Check("在穿越目录中新建文件夹返回 400", traversal == HttpStatusCode.BadRequest, ((int)traversal).ToString());

        var (roStatus, _) = await PostJsonAsync(roApi, "/api/mkdir", new { path = "", name = "ro-dir" });
        TestRunner.Check("只读共享新建文件夹返回 403", roStatus == HttpStatusCode.Forbidden, ((int)roStatus).ToString());

        var (noHeader, _) = await PostJsonAsync(api, "/api/mkdir", new { path = "", name = "no-header" }, withHeader: false);
        TestRunner.Check("缺少 X-LSS-Request 头的新建文件夹返回 403", noHeader == HttpStatusCode.Forbidden, ((int)noHeader).ToString());

        var (concurrentStatus, _) = await PostJsonAsync(api, "/api/mkdir", new { path = "", name = "并发" });
        TestRunner.Check("创建并发上传目录", concurrentStatus == HttpStatusCode.Created, ((int)concurrentStatus).ToString());
    }

    private static async Task ConcurrentUploadsAsync(HttpClient api, string root)
    {
        const int count = 6;
        const int size = 256 * 1024;

        var tasks = Enumerable.Range(1, count).Select(async i =>
        {
            var data = new byte[size];
            Array.Fill(data, (byte)i);
            var (status, body) = await UploadAsync(api, "并发", $"part{i}.bin", data);
            return (Index: i, Status: status, Name: JsonString(body, "name"), Data: data, Body: body);
        }).ToArray();

        var results = await Task.WhenAll(tasks);

        var allCreated = results.All(r => r.Status == HttpStatusCode.Created && r.Name == $"part{r.Index}.bin");
        TestRunner.Check("6 路并发上传全部返回 201 且名称正确", allCreated,
            string.Join("; ", results.Select(r => $"{r.Index}:{(int)r.Status}:{r.Name}")));

        var allOnDisk = results.All(r =>
        {
            var path = Path.Combine(root, "并发", $"part{r.Index}.bin");
            return File.Exists(path) && new FileInfo(path).Length == size && File.ReadAllBytes(path).SequenceEqual(r.Data);
        });
        TestRunner.Check("并发上传文件内容完整且互不串写", allOnDisk);

        var tempFiles = Directory.EnumerateFiles(root, ".lss-upload-*.tmp", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != ".lss-upload-secret.tmp")
            .ToList();
        TestRunner.Check("并发上传结束后无临时文件", tempFiles.Count == 0, string.Join(",", tempFiles));
    }

    private static async Task AbortedUploadAsync(HttpClient api, string root)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/upload?dir=&name=aborted.bin&overwrite=false")
        {
            Content = new AbortingContent()
        };
        req.Headers.TryAddWithoutValidation(UiHeader, "1");

        try
        {
            using var res = await api.SendAsync(req);
        }
        catch (Exception)
        {
            // 客户端模拟中断，预期抛出
        }

        var cleaned = false;
        for (var i = 0; i < 30; i++)
        {
            var leftovers = Directory.EnumerateFiles(root, ".lss-upload-*.tmp", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f) != ".lss-upload-secret.tmp")
                .ToList();
            if (leftovers.Count == 0)
            {
                cleaned = true;
                break;
            }
            await Task.Delay(100);
        }

        TestRunner.Check("上传中断后临时文件被清理", cleaned);
        TestRunner.Check("上传中断不会留下半成品目标文件", !File.Exists(Path.Combine(root, "aborted.bin")));
    }

    private static async Task DownloadsAndRangesAsync(HttpClient api, string root)
    {
        var expected = File.ReadAllBytes(Path.Combine(root, "hello.txt"));

        var (status, data, headers, contentHeaders) = await GetBytesAsync(api, "/api/download?path=hello.txt");
        TestRunner.Check("文件下载返回 200 且内容一致", status == HttpStatusCode.OK && data.SequenceEqual(expected), $"{(int)status} len={data.Length}");
        TestRunner.Check("下载响应带 attachment 文件名",
            contentHeaders.ContentDisposition?.DispositionType == "attachment"
            && contentHeaders.ContentDisposition.FileName?.Trim('"') == "hello.txt",
            contentHeaders.ContentDisposition?.ToString());
        TestRunner.Check("下载响应声明支持 Range", headers.AcceptRanges.Contains("bytes"), string.Join(",", headers.AcceptRanges));

        var (rangeStatus, rangeData, _, rangeContentHeaders) = await GetBytesAsync(api, "/api/download?path=hello.txt", "bytes=2-5");
        TestRunner.Check("Range 请求返回 206 且数据正确",
            rangeStatus == HttpStatusCode.PartialContent && rangeData.SequenceEqual(expected.Skip(2).Take(4)),
            $"{(int)rangeStatus} [{Encoding.UTF8.GetString(rangeData)}]");
        TestRunner.Check("Content-Range 头正确",
            rangeContentHeaders.ContentRange?.ToString() == $"bytes 2-5/{expected.Length}",
            rangeContentHeaders.ContentRange?.ToString());

        var (beyondStatus, _, _, _) = await GetBytesAsync(api, "/api/download?path=hello.txt", "bytes=999999-");
        TestRunner.Check("越界 Range 返回 416", beyondStatus == HttpStatusCode.RequestedRangeNotSatisfiable, ((int)beyondStatus).ToString());

        var (viewStatus, viewData, _, viewContentHeaders) = await GetBytesAsync(api, "/api/view?path=readme.txt");
        var readme = File.ReadAllBytes(Path.Combine(root, "readme.txt"));
        TestRunner.Check("文本预览返回 200 且为 text/plain",
            viewStatus == HttpStatusCode.OK && viewContentHeaders.ContentType?.MediaType == "text/plain" && viewData.SequenceEqual(readme),
            $"{viewContentHeaders.ContentType}");
        TestRunner.Check("预览不强制下载", viewContentHeaders.ContentDisposition == null, viewContentHeaders.ContentDisposition?.ToString());

        var (previewRangeStatus, previewRangeData, _, _) = await GetBytesAsync(api, "/api/view?path=readme.txt", "bytes=0-8");
        TestRunner.Check("预览接口支持 Range",
            previewRangeStatus == HttpStatusCode.PartialContent && previewRangeData.SequenceEqual(readme.Take(9)),
            $"{(int)previewRangeStatus} len={previewRangeData.Length}");
    }

    private static async Task PreviewSecurityAsync(HttpClient api, string root)
    {
        var (viewStatus, viewData, viewResponseHeaders, viewContentHeaders) = await GetBytesAsync(api, "/api/view?path=evil.html");
        TestRunner.Check("HTML 在线预览以 text/plain 返回",
            viewStatus == HttpStatusCode.OK && viewContentHeaders.ContentType?.MediaType == "text/plain" && Encoding.UTF8.GetString(viewData).Contains("<script>"),
            $"{viewContentHeaders.ContentType}");
        TestRunner.Check("预览响应带 nosniff",
            viewResponseHeaders.TryGetValues("X-Content-Type-Options", out var nosniff) && nosniff.Contains("nosniff"),
            string.Join("; ", viewResponseHeaders.Select(h => $"{h.Key}={string.Join(",", h.Value)}")));

        var (downloadStatus, _, _, downloadHeaders) = await GetBytesAsync(api, "/api/download?path=evil.html");
        TestRunner.Check("HTML 下载仍以附件返回",
            downloadStatus == HttpStatusCode.OK
            && downloadHeaders.ContentType?.MediaType == "text/html"
            && downloadHeaders.ContentDisposition?.DispositionType == "attachment",
            $"{downloadHeaders.ContentType} / {downloadHeaders.ContentDisposition}");

        var (imgStatus, imgData, _, imgHeaders) = await GetBytesAsync(api, "/api/view?path=" + Uri.EscapeDataString("Photos/设计稿.png"));
        TestRunner.Check("PNG 预览返回 image/png 且内容一致",
            imgStatus == HttpStatusCode.OK && imgHeaders.ContentType?.MediaType == "image/png"
            && imgData.SequenceEqual(File.ReadAllBytes(Path.Combine(root, "Photos", "设计稿.png"))),
            $"{imgHeaders.ContentType}");

        File.WriteAllBytes(Path.Combine(root, "setup.exe"), new byte[] { 0x4D, 0x5A });
        var (exeStatus, exeBody) = await GetTextAsync(api, "/api/view?path=setup.exe");
        TestRunner.Check("可执行文件拒绝在线预览（415）", exeStatus == HttpStatusCode.UnsupportedMediaType && exeBody.Contains("不支持在线预览"), $"{(int)exeStatus} {exeBody}");

        var (missingStatus, _) = await GetTextAsync(api, "/api/view?path=missing.txt");
        TestRunner.Check("预览不存在的文件返回 404", missingStatus == HttpStatusCode.NotFound, ((int)missingStatus).ToString());
    }

    private static async Task ZipDownloadsAsync(HttpClient api, string root)
    {
        // 文件夹 GET -> 流式 ZIP
        var (folderStatus, folderZip, _, folderHeaders) = await GetBytesAsync(api, "/api/download?path=Photos");
        var folderEntries = ReadZip(folderZip);
        TestRunner.Check("文件夹下载返回 ZIP",
            folderStatus == HttpStatusCode.OK
            && folderHeaders.ContentType?.MediaType == "application/zip"
            && RawContentDisposition(folderHeaders).Contains("Photos.zip"),
            $"{folderHeaders.ContentType} / {RawContentDisposition(folderHeaders)}");
        TestRunner.Check("文件夹 ZIP 包含带目录前缀的条目",
            folderEntries.ContainsKey("Photos/设计稿.png")
            && folderEntries["Photos/设计稿.png"].SequenceEqual(File.ReadAllBytes(Path.Combine(root, "Photos", "设计稿.png"))),
            string.Join(",", folderEntries.Keys));

        // 中文文件夹 ZIP 文件名使用 RFC 5987 filename*
        var (cnStatus, cnZip, _, cnHeaders) = await GetBytesAsync(api, "/api/download?path=" + Uri.EscapeDataString("并发"));
        var cnDisposition = RawContentDisposition(cnHeaders);
        var cnEntries = ReadZip(cnZip);
        TestRunner.Check("中文文件夹 ZIP 下载成功", cnStatus == HttpStatusCode.OK && cnEntries.Count == 6, $"{(int)cnStatus} entries={cnEntries.Count}");
        TestRunner.Check("中文 ZIP 文件名按 UTF-8 编码", cnDisposition.Contains("filename*=UTF-8''%E5%B9%B6%E5%8F%91.zip", StringComparison.OrdinalIgnoreCase), cnDisposition);
        TestRunner.Check("中文 ZIP 条目名保持 UTF-8", cnEntries.ContainsKey("并发/part1.bin") && cnEntries.ContainsKey("并发/part6.bin"), string.Join(",", cnEntries.Keys));

        // 多选 POST -> 流式 ZIP
        var form = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("dir", "Documents"),
            new KeyValuePair<string, string>("name", "会议记录.md"),
            new KeyValuePair<string, string>("name", "预算.txt")
        });
        using (var res = await api.PostAsync("/api/zip", form))
        {
            var zipBytes = await res.Content.ReadAsByteArrayAsync();
            var entries = ReadZip(zipBytes);
            var disposition = res.Content.Headers.GetValues("Content-Disposition").FirstOrDefault() ?? string.Empty;
            TestRunner.Check("多选打包返回 ZIP 且文件名来自当前目录",
                res.StatusCode == HttpStatusCode.OK && res.Content.Headers.ContentType?.MediaType == "application/zip" && disposition.Contains("Documents.zip"),
                $"{res.StatusCode} {res.Content.Headers.ContentType} / {disposition}");
            TestRunner.Check("多选 ZIP 条目与内容正确",
                entries.Count == 2
                && entries.ContainsKey("会议记录.md") && entries.ContainsKey("预算.txt")
                && entries["预算.txt"].SequenceEqual(File.ReadAllBytes(Path.Combine(root, "Documents", "预算.txt"))),
                string.Join(",", entries.Keys));
        }

        // 单个文件夹 POST -> 以文件夹名命名 ZIP
        var folderForm = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("dir", ""),
            new KeyValuePair<string, string>("name", "Photos")
        });
        using (var res = await api.PostAsync("/api/zip", folderForm))
        {
            var bytes = await res.Content.ReadAsByteArrayAsync();
            var entries = ReadZip(bytes);
            var disposition = res.Content.Headers.GetValues("Content-Disposition").FirstOrDefault() ?? string.Empty;
            TestRunner.Check("POST 单文件夹打包以文件夹命名", res.StatusCode == HttpStatusCode.OK && disposition.Contains("Photos.zip"), disposition);
            TestRunner.Check("POST 单文件夹 ZIP 条目正确", entries.ContainsKey("Photos/设计稿.png"), string.Join(",", entries.Keys));
        }

        // 参数错误
        using (var res = await api.PostAsync("/api/zip", new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("dir", "") })))
        {
            TestRunner.Check("未选择项目打包返回 400", res.StatusCode == HttpStatusCode.BadRequest, ((int)res.StatusCode).ToString());
        }

        using (var res = await api.PostAsync("/api/zip", new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("dir", ""),
            new KeyValuePair<string, string>("name", "missing.txt")
        })))
        {
            TestRunner.Check("打包不存在的项目返回 404", res.StatusCode == HttpStatusCode.NotFound, ((int)res.StatusCode).ToString());
        }

        using (var res = await api.PostAsync("/api/zip", new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("dir", ".."),
            new KeyValuePair<string, string>("name", "readme.txt")
        })))
        {
            TestRunner.Check("打包穿越目录返回 400", res.StatusCode == HttpStatusCode.BadRequest, ((int)res.StatusCode).ToString());
        }

        using (var res = await api.PostAsync("/api/zip", new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("dir", ""),
            new KeyValuePair<string, string>("name", "../readme.txt")
        })))
        {
            TestRunner.Check("打包名称含路径分隔符返回 400", res.StatusCode == HttpStatusCode.BadRequest, ((int)res.StatusCode).ToString());
        }
    }

    private static async Task TraversalAsync(HttpClient api)
    {
        string[] dangerous =
        {
            "..",
            "../..",
            "..\\..",
            "C:\\Windows",
            "Documents/../../x",
            "hello.txt:ads",
            "hello.txt.",
            "..%2f..%2fWindows",
            ".lss-upload-abc.tmp"
        };

        var allowed = new[] { HttpStatusCode.BadRequest, HttpStatusCode.Forbidden, HttpStatusCode.NotFound };

        foreach (var path in dangerous)
        {
            var q = Uri.EscapeDataString(path);
            var list = await GetTextAsync(api, "/api/list?path=" + q);
            var download = await GetTextAsync(api, "/api/download?path=" + q);
            var view = await GetTextAsync(api, "/api/view?path=" + q);

            var ok = allowed.Contains(list.Status) && allowed.Contains(download.Status) && allowed.Contains(view.Status);
            TestRunner.Check($"危险路径被拒绝: {path}", ok,
                $"list={(int)list.Status} download={(int)download.Status} view={(int)view.Status}");
        }

        var (status, _) = await GetTextAsync(api, "/api/download?path=readme.txt");
        TestRunner.Check("危险路径测试后正常文件仍可下载", status == HttpStatusCode.OK, ((int)status).ToString());
    }

    private static async Task DeleteAsync(HttpClient api, HttpClient roApi, string root)
    {
        var (s1, b1) = await PostJsonAsync(api, "/api/delete", new
        {
            dir = "",
            names = new[] { "hello (1).txt", "empty.txt", "Documents (1)", "新文件夹" }
        });
        TestRunner.Check("批量删除文件与文件夹",
            s1 == HttpStatusCode.OK && JsonInt(b1, "deleted") == 4 && JsonErrors(b1).Count == 0, b1);
        TestRunner.Check("删除后磁盘上已不存在",
            !File.Exists(Path.Combine(root, "hello (1).txt")) && !File.Exists(Path.Combine(root, "empty.txt"))
            && !File.Exists(Path.Combine(root, "Documents (1)")) && !Directory.Exists(Path.Combine(root, "新文件夹")));

        var (s2, b2) = await PostJsonAsync(api, "/api/delete", new { dir = "", names = new[] { "并发" } });
        TestRunner.Check("递归删除文件夹",
            s2 == HttpStatusCode.OK && JsonInt(b2, "deleted") == 1 && JsonErrors(b2).Count == 0 && !Directory.Exists(Path.Combine(root, "并发")), b2);

        var (s3, b3) = await PostJsonAsync(api, "/api/delete", new { dir = "", names = new[] { "../readme.txt" } });
        TestRunner.Check("删除穿越名称被拒绝且原文件保留",
            s3 == HttpStatusCode.OK && JsonInt(b3, "deleted") == 0 && JsonErrors(b3).Count == 1 && File.Exists(Path.Combine(root, "readme.txt")), b3);

        var (s4, b4) = await PostJsonAsync(api, "/api/delete", new { dir = "", names = new[] { "no-such-file.txt" } });
        TestRunner.Check("删除不存在的项目返回错误明细",
            s4 == HttpStatusCode.OK && JsonInt(b4, "deleted") == 0 && JsonErrors(b4).Count == 1, b4);

        var (roStatus, _) = await PostJsonAsync(roApi, "/api/delete", new { dir = "", names = new[] { "只读说明.txt" } });
        TestRunner.Check("只读共享删除返回 403", roStatus == HttpStatusCode.Forbidden, ((int)roStatus).ToString());

        var (s5, b5) = await PostJsonAsync(api, "/api/delete", new { dir = "", names = new[] { "Photos" } });
        TestRunner.Check("删除测试文件夹 Photos",
            s5 == HttpStatusCode.OK && JsonInt(b5, "deleted") == 1 && !Directory.Exists(Path.Combine(root, "Photos")), b5);
    }

    private static async Task ReadOnlyShareAsync(HttpClient roApi)
    {
        var (listStatus, listBody) = await GetTextAsync(roApi, "/api/list");
        var names = ListNames(listBody);
        TestRunner.Check("只读共享可浏览", listStatus == HttpStatusCode.OK && names.Contains("只读说明.txt") && names.Contains("只读资料"), string.Join(",", names));

        var (dlStatus, dlData, _, _) = await GetBytesAsync(roApi, "/api/download?path=" + Uri.EscapeDataString("只读说明.txt"));
        TestRunner.Check("只读共享可下载", dlStatus == HttpStatusCode.OK && Encoding.UTF8.GetString(dlData).Contains("只读文件"), $"{(int)dlStatus}");

        var (zipStatus, zipData, _, _) = await GetBytesAsync(roApi, "/api/download?path=" + Uri.EscapeDataString("只读资料"));
        var entries = zipStatus == HttpStatusCode.OK ? ReadZip(zipData) : new Dictionary<string, byte[]>();
        TestRunner.Check("只读共享可打包下载文件夹", zipStatus == HttpStatusCode.OK && entries.ContainsKey("只读资料/说明.txt"), $"{(int)zipStatus} [{string.Join(",", entries.Keys)}]");

        var (uploadStatus, _) = await UploadAsync(roApi, "", "ro-again.txt", new byte[] { 1 });
        TestRunner.Check("只读共享仍拒绝上传", uploadStatus == HttpStatusCode.Forbidden, ((int)uploadStatus).ToString());
    }

    // ---------- HTTP 辅助 ----------

    private static async Task<(HttpStatusCode Status, string Body)> GetTextAsync(HttpClient client, string url)
    {
        using var res = await client.GetAsync(url);
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private static async Task<(HttpStatusCode Status, string Body)> PostJsonAsync(HttpClient client, string url, object payload, bool withHeader = true)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        if (withHeader) req.Headers.TryAddWithoutValidation(UiHeader, "1");

        using var res = await client.SendAsync(req);
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private static async Task<(HttpStatusCode Status, string Body)> UploadAsync(
        HttpClient client, string dir, string name, byte[] data, bool overwrite = false, bool withHeader = true)
    {
        var url = $"/api/upload?dir={Uri.EscapeDataString(dir)}&name={Uri.EscapeDataString(name)}&overwrite={(overwrite ? "true" : "false")}";
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new ByteArrayContent(data)
        };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        if (withHeader) req.Headers.TryAddWithoutValidation(UiHeader, "1");

        using var res = await client.SendAsync(req);
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private static async Task<(HttpStatusCode Status, byte[] Data, HttpResponseHeaders Headers, HttpContentHeaders ContentHeaders)> GetBytesAsync(
        HttpClient client, string url, string? range = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (range != null) req.Headers.TryAddWithoutValidation("Range", range);

        using var res = await client.SendAsync(req);
        var data = await res.Content.ReadAsByteArrayAsync();
        return (res.StatusCode, data, res.Headers, res.Content.Headers);
    }

    private static async Task<bool> CanConnectAsync(int port)
    {
        try
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await client.ConnectAsync(IPAddress.Loopback, port, cts.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // ---------- JSON / ZIP 解析 ----------

    private static string? JsonString(string body, string property)
    {
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static int JsonInt(string body, string property)
    {
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : -1;
    }

    private static bool? JsonBool(string body, string property)
    {
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.TryGetProperty(property, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;
    }

    private static List<string> JsonErrors(string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Array)
            return new List<string>();
        return errors.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
    }

    private static List<string> ListNames(string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
            return new List<string>();
        return entries.EnumerateArray().Select(e => e.GetProperty("name").GetString() ?? string.Empty).ToList();
    }

    private static Dictionary<string, byte[]> ReadZip(byte[] data)
    {
        using var ms = new MemoryStream(data);
        using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            result[entry.FullName] = buffer.ToArray();
        }
        return result;
    }

    private static string RawContentDisposition(HttpContentHeaders headers)
    {
        return headers.TryGetValues("Content-Disposition", out var values)
            ? string.Join("; ", values)
            : string.Empty;
    }

    /// <summary>发送 64KB 后主动抛错，模拟浏览器/网络中断上传。</summary>
    private sealed class AbortingContent : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync(new byte[64 * 1024]);
            await stream.FlushAsync();
            await Task.Delay(50);
            throw new IOException("simulated client disconnect");
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 1024 * 1024;
            return true;
        }
    }
}
