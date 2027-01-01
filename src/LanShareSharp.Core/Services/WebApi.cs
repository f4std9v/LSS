using System.Buffers;
using System.IO;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using LanShareSharp.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace LanShareSharp.Services;

public sealed record MkdirRequest(string? Path, string? Name);

public sealed record DeleteRequest(string? Dir, List<string>? Names);

/// <summary>共享服务的全部 HTTP 端点：网页、目录 API、下载/预览、并发上传、ZIP 打包与文件管理。</summary>
public static class WebApi
{
    public static void Map(WebApplication app, ShareConfig share)
    {
        var api = new ShareEndpoints(share);

        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            await next();
        });

        app.MapGet("/", (HttpContext http) => WebAssets.Serve(http, WebAssets.IndexHtml, "text/html; charset=utf-8"));
        app.MapGet("/index.html", (HttpContext http) => WebAssets.Serve(http, WebAssets.IndexHtml, "text/html; charset=utf-8"));
        app.MapGet("/app.css", (HttpContext http) => WebAssets.Serve(http, WebAssets.Css, "text/css; charset=utf-8"));
        app.MapGet("/app.js", (HttpContext http) => WebAssets.Serve(http, WebAssets.Js, "text/javascript; charset=utf-8"));
        app.MapGet("/favicon.svg", (HttpContext http) => WebAssets.Serve(http, WebAssets.Favicon, "image/svg+xml"));
        app.MapGet("/favicon.ico", (HttpContext http) => WebAssets.Serve(http, WebAssets.Favicon, "image/svg+xml"));

        app.MapGet("/api/info", () => Results.Json(new
        {
            name = share.Name,
            allowWrite = share.AllowWrite,
            version = AppVersion.Current
        }));

        app.MapGet("/api/list", (HttpContext http) => ExecuteAsync(http, api.ListAsync(http)));
        app.MapGet("/api/download", (HttpContext http) => ExecuteAsync(http, api.DownloadAsync(http)));
        app.MapGet("/api/view", (HttpContext http) => ExecuteAsync(http, api.ViewAsync(http)));
        app.MapPost("/api/upload", (HttpContext http) => ExecuteAsync(http, api.UploadAsync(http)));
        app.MapPost("/api/mkdir", (HttpContext http) => ExecuteAsync(http, api.MkdirAsync(http)));
        app.MapPost("/api/delete", (HttpContext http) => ExecuteAsync(http, api.DeleteAsync(http)));
        app.MapPost("/api/zip", (HttpContext http) => ExecuteAsync(http, api.ZipAsync(http)));
    }

    /// <summary>显式执行 IResult，避免被绑定为丢弃返回值的 RequestDelegate。</summary>
    private static async Task ExecuteAsync(HttpContext http, Task<IResult> resultTask)
    {
        try
        {
            var result = await resultTask.ConfigureAwait(false);
            await result.ExecuteAsync(http).ConfigureAwait(false);
        }
        catch (Exception) when (!http.Response.HasStarted)
        {
            http.Response.Clear();
            http.Response.StatusCode = 500;
            http.Response.ContentType = "application/json; charset=utf-8";
            await http.Response.WriteAsync("{\"error\":\"服务器内部错误\"}").ConfigureAwait(false);
        }
    }

    private sealed class ShareEndpoints
    {
        private const string TempPrefix = ".lss-upload-";
        private const string UiRequestHeader = "X-LSS-Request";
        private const int CopyBufferSize = 1024 * 1024;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private static readonly char[] Separators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };

        // 跨平台策略：无论在 Windows 还是 Linux，都拒绝 Windows 非法字符、ADS 冒号与保留设备名，
        // 保证同一个共享目录从 Windows / 手机 / 树莓派访问时行为一致。
        private static readonly bool IsWindows = OperatingSystem.IsWindows();
        private static readonly StringComparison PathComparison = IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        private static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars()
            .Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' })
            .Distinct()
            .ToArray();

        private static readonly EnumerationOptions ListingOptions = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint
        };

        private static readonly EnumerationOptions ZipOptions = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint
        };

        private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
            { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".avif", ".ico" };

        private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
            { ".mp4", ".webm", ".mov", ".m4v", ".ogv" };

        private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
            { ".mp3", ".wav", ".ogg", ".oga", ".m4a", ".flac", ".aac" };

        private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".log", ".csv", ".json", ".xml", ".yaml", ".yml", ".ini", ".conf",
            ".js", ".ts", ".jsx", ".tsx", ".css", ".html", ".htm", ".cs", ".cpp", ".c", ".h",
            ".py", ".java", ".go", ".rs", ".php", ".sh", ".bat", ".ps1", ".sql"
        };

        private static readonly Dictionary<string, string> MimeTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".txt"] = "text/plain; charset=utf-8",
            [".md"] = "text/plain; charset=utf-8",
            [".log"] = "text/plain; charset=utf-8",
            [".csv"] = "text/csv; charset=utf-8",
            [".json"] = "application/json; charset=utf-8",
            [".xml"] = "application/xml; charset=utf-8",
            [".yaml"] = "text/plain; charset=utf-8",
            [".yml"] = "text/plain; charset=utf-8",
            [".ini"] = "text/plain; charset=utf-8",
            [".conf"] = "text/plain; charset=utf-8",
            [".html"] = "text/html; charset=utf-8",
            [".htm"] = "text/html; charset=utf-8",
            [".css"] = "text/css; charset=utf-8",
            [".js"] = "text/javascript; charset=utf-8",
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".gif"] = "image/gif",
            [".webp"] = "image/webp",
            [".bmp"] = "image/bmp",
            [".avif"] = "image/avif",
            [".ico"] = "image/x-icon",
            [".svg"] = "image/svg+xml",
            [".mp4"] = "video/mp4",
            [".m4v"] = "video/mp4",
            [".webm"] = "video/webm",
            [".mov"] = "video/quicktime",
            [".ogv"] = "video/ogg",
            [".mkv"] = "video/x-matroska",
            [".avi"] = "video/x-msvideo",
            [".mp3"] = "audio/mpeg",
            [".wav"] = "audio/wav",
            [".ogg"] = "audio/ogg",
            [".oga"] = "audio/ogg",
            [".m4a"] = "audio/mp4",
            [".flac"] = "audio/flac",
            [".aac"] = "audio/aac",
            [".pdf"] = "application/pdf",
            [".zip"] = "application/zip",
            [".rar"] = "application/vnd.rar",
            [".7z"] = "application/x-7z-compressed",
            [".gz"] = "application/gzip",
            [".tar"] = "application/x-tar",
            [".doc"] = "application/msword",
            [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            [".xls"] = "application/vnd.ms-excel",
            [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            [".ppt"] = "application/vnd.ms-powerpoint",
            [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            [".exe"] = "application/vnd.microsoft.portable-executable",
            [".msi"] = "application/x-msi",
            [".iso"] = "application/x-iso9660-image",
            [".apk"] = "application/vnd.android.package-archive",
            [".woff"] = "font/woff",
            [".woff2"] = "font/woff2",
            [".ttf"] = "font/ttf"
        };

        private readonly ShareConfig _share;
        private readonly bool _allowWrite;
        private readonly string _rootFull;
        private readonly string _rootPrefix;

        public ShareEndpoints(ShareConfig share)
        {
            _share = share;
            _allowWrite = share.AllowWrite;
            _rootFull = NormalizeRoot(share.RootPath);
            _rootPrefix = _rootFull.EndsWith(Path.DirectorySeparatorChar)
                ? _rootFull
                : _rootFull + Path.DirectorySeparatorChar;
        }

        // ---------- 目录浏览 ----------

        public Task<IResult> ListAsync(HttpContext http)
        {
            var relative = http.Request.Query["path"].ToString();
            if (!TryResolve(relative, out var fullPath, out var normalized, out var error))
                return Task.FromResult(error!);

            if (!Directory.Exists(fullPath))
                return Task.FromResult(Error(404, "文件夹不存在"));

            try
            {
                var entries = new List<object>();
                var directory = new DirectoryInfo(fullPath);
                foreach (var info in directory.EnumerateFileSystemInfos("*", ListingOptions))
                {
                    if (IsTempName(info.Name)) continue;

                    try
                    {
                        var isDirectory = info is DirectoryInfo;
                        long size = 0;
                        if (info is FileInfo fileInfo) size = fileInfo.Length;

                        entries.Add(new
                        {
                            name = info.Name,
                            isDirectory,
                            size,
                            modifiedUtc = info.LastWriteTimeUtc
                        });
                    }
                    catch (IOException)
                    {
                        // 文件在枚举过程中被删除/移动，跳过
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // 单个条目无权限，跳过
                    }
                }

                var displayName = normalized.Length == 0
                    ? _share.Name
                    : normalized.Split('/')[^1];

                return Task.FromResult(Results.Json(new
                {
                    path = normalized,
                    name = displayName,
                    entries
                }));
            }
            catch (UnauthorizedAccessException)
            {
                return Task.FromResult(Error(403, "没有权限读取该文件夹"));
            }
            catch (DirectoryNotFoundException)
            {
                return Task.FromResult(Error(404, "文件夹不存在"));
            }
            catch (IOException ex)
            {
                return Task.FromResult(Error(500, $"读取文件夹失败：{ex.Message}"));
            }
        }

        // ---------- 下载（文件直传 / 文件夹流式 ZIP） ----------

        public Task<IResult> DownloadAsync(HttpContext http)
        {
            var relative = http.Request.Query["path"].ToString();
            if (!TryResolve(relative, out var fullPath, out var normalized, out var error))
                return Task.FromResult(error!);

            if (File.Exists(fullPath))
            {
                try
                {
                    return Task.FromResult(BuildFileResult(fullPath, Path.GetFileName(fullPath)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return Task.FromResult(Error(403, "无法读取该文件，可能正被其他程序占用"));
                }
            }

            if (Directory.Exists(fullPath))
            {
                var entries = new List<ZipEntry>();
                try
                {
                    if (normalized.Length == 0)
                    {
                        CollectZipEntries(fullPath, string.Empty, entries, http.RequestAborted);
                        return Task.FromResult(BuildZipResult(http, entries, SanitizeFileName(_share.Name) + ".zip"));
                    }

                    var folderName = normalized.Split('/')[^1];
                    CollectZipEntries(fullPath, folderName, entries, http.RequestAborted);
                    return Task.FromResult(BuildZipResult(http, entries, folderName + ".zip"));
                }
                catch (UnauthorizedAccessException)
                {
                    return Task.FromResult(Error(403, "没有权限读取该文件夹"));
                }
                catch (IOException ex)
                {
                    return Task.FromResult(Error(500, $"打包失败：{ex.Message}"));
                }
            }

            return Task.FromResult(Error(404, "文件或文件夹不存在"));
        }

        // ---------- 在线预览（仅安全类型，支持 Range） ----------

        public Task<IResult> ViewAsync(HttpContext http)
        {
            var relative = http.Request.Query["path"].ToString();
            if (!TryResolve(relative, out var fullPath, out _, out var error))
                return Task.FromResult(error!);

            if (!File.Exists(fullPath))
                return Task.FromResult(Error(404, "文件不存在"));

            var contentType = GetPreviewContentType(fullPath);
            if (contentType == null)
                return Task.FromResult(Error(415, "该文件类型不支持在线预览，请下载后查看"));

            try
            {
                return Task.FromResult(BuildFileResult(fullPath, null, contentType));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Task.FromResult(Error(403, "无法读取该文件，可能正被其他程序占用"));
            }
        }

        // ---------- 流式上传（一个请求一个文件，支持并发） ----------

        public async Task<IResult> UploadAsync(HttpContext http)
        {
            if (!HasUiHeader(http)) return Error(403, "非法请求来源");
            if (!_allowWrite) return Error(403, "当前共享为只读模式，无法上传文件");

            var dirRelative = http.Request.Query["dir"].ToString();
            var name = http.Request.Query["name"].ToString();
            var overwrite = string.Equals(http.Request.Query["overwrite"].ToString(), "true", StringComparison.OrdinalIgnoreCase);

            if (!TryResolve(dirRelative, out var dirFull, out _, out var error)) return error!;
            if (!Directory.Exists(dirFull)) return Error(404, "目标文件夹不存在");

            var nameError = ValidateNewName(name);
            if (nameError != null) return Error(400, nameError);

            var tempPath = Path.Combine(dirFull, TempPrefix + Guid.NewGuid().ToString("N") + ".tmp");
            long total;

            try
            {
                await using (var fileStream = new FileStream(
                    tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    CopyBufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    await http.Request.Body.CopyToAsync(fileStream, CopyBufferSize, http.RequestAborted);
                    total = fileStream.Length;
                }

                string finalName;

                if (overwrite)
                {
                    var destPath = Path.Combine(dirFull, name);
                    if (Directory.Exists(destPath))
                        return Error(409, "同名文件夹已存在，无法覆盖");
                    if (File.Exists(destPath) && IsReparsePoint(destPath))
                        return Error(403, "目标文件是符号链接，无法覆盖");

                    File.Move(tempPath, destPath, overwrite: true);
                    finalName = name;
                }
                else
                {
                    finalName = MoveToUniqueName(dirFull, name, tempPath);
                }

                return Results.Json(new
                {
                    name = finalName,
                    size = total,
                    renamed = !string.Equals(finalName, name, StringComparison.Ordinal)
                }, statusCode: 201);
            }
            catch (OperationCanceledException)
            {
                return Error(499, "上传已取消");
            }
            catch (BadHttpRequestException)
            {
                return Error(400, "上传中断，文件未保存完整");
            }
            catch (UnauthorizedAccessException)
            {
                return Error(403, "没有权限写入该文件夹");
            }
            catch (IOException)
            {
                return Error(500, "写入文件失败，请检查磁盘空间或文件是否被占用");
            }
            finally
            {
                TryDeleteFile(tempPath);
            }
        }

        // ---------- 新建文件夹 ----------

        public async Task<IResult> MkdirAsync(HttpContext http)
        {
            if (!HasUiHeader(http)) return Error(403, "非法请求来源");
            if (!_allowWrite) return Error(403, "当前共享为只读模式，无法新建文件夹");

            var request = await ReadJsonAsync<MkdirRequest>(http);
            if (request == null) return Error(400, "请求格式不正确");

            if (!TryResolve(request.Path, out var dirFull, out _, out var error)) return error!;
            if (!Directory.Exists(dirFull)) return Error(404, "当前文件夹不存在");

            var name = request.Name ?? string.Empty;
            var nameError = ValidateNewName(name);
            if (nameError != null) return Error(400, nameError);

            var target = Path.Combine(dirFull, name);
            if (File.Exists(target) || Directory.Exists(target))
                return Error(409, "同名文件或文件夹已存在");

            try
            {
                Directory.CreateDirectory(target);
                return Results.Json(new { name }, statusCode: 201);
            }
            catch (UnauthorizedAccessException)
            {
                return Error(403, "没有权限在该文件夹中创建目录");
            }
            catch (IOException ex)
            {
                return Error(500, $"新建文件夹失败：{ex.Message}");
            }
        }

        // ---------- 删除文件 / 文件夹 ----------

        public async Task<IResult> DeleteAsync(HttpContext http)
        {
            if (!HasUiHeader(http)) return Error(403, "非法请求来源");
            if (!_allowWrite) return Error(403, "当前共享为只读模式，无法删除文件");

            var request = await ReadJsonAsync<DeleteRequest>(http);
            if (request == null) return Error(400, "请求格式不正确");

            if (!TryResolve(request.Dir, out var dirFull, out _, out var error)) return error!;
            if (!Directory.Exists(dirFull)) return Error(404, "当前文件夹不存在");

            var names = request.Names?.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).ToList() ?? new List<string>();
            if (names.Count == 0) return Error(400, "没有选择要删除的项目");
            if (names.Count > 5000) return Error(400, "一次删除的项目过多");

            var deleted = 0;
            var errors = new List<string>();

            foreach (var rawName in names)
            {
                var name = rawName!;
                var nameError = ValidateNewName(name);
                if (nameError != null)
                {
                    errors.Add($"“{name}”：{nameError}");
                    continue;
                }

                var target = Path.Combine(dirFull, name);
                try
                {
                    if (File.Exists(target))
                    {
                        if (IsReparsePoint(target))
                        {
                            errors.Add($"“{name}”：不支持删除符号链接");
                            continue;
                        }

                        File.Delete(target);
                        deleted++;
                    }
                    else if (Directory.Exists(target))
                    {
                        if (IsReparsePoint(target) || ContainsReparsePointRecursive(target))
                        {
                            errors.Add($"“{name}”：文件夹内包含符号链接或目录联接，已拒绝删除");
                            continue;
                        }

                        Directory.Delete(target, recursive: true);
                        deleted++;
                    }
                    else
                    {
                        errors.Add($"“{name}”：不存在或已被移动");
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    errors.Add($"“{name}”：没有权限删除");
                }
                catch (IOException ex)
                {
                    errors.Add($"“{name}”：{ex.Message}");
                }
            }

            return Results.Json(new { deleted, errors });
        }

        // ---------- 选中多项 / 当前目录流式 ZIP 下载 ----------

        public async Task<IResult> ZipAsync(HttpContext http)
        {
            if (!http.Request.HasFormContentType) return Error(400, "请求格式不正确");

            IFormCollection form;
            try
            {
                form = await http.Request.ReadFormAsync(http.RequestAborted);
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or BadHttpRequestException)
            {
                return Error(400, "请求格式不正确或选择的项目过多");
            }

            var dirRelative = form["dir"].ToString();
            if (!TryResolve(dirRelative, out var dirFull, out var dirNormalized, out var error)) return error!;
            if (!Directory.Exists(dirFull)) return Error(404, "当前文件夹不存在");

            var names = new List<string>();
            foreach (var value in form["name"])
            {
                if (string.IsNullOrWhiteSpace(value)) continue;
                var name = value!;
                if (!names.Contains(name, StringComparer.Ordinal)) names.Add(name);
            }

            if (names.Count == 0) return Error(400, "没有选择要下载的项目");

            var entries = new List<ZipEntry>();
            var singleFolder = false;

            try
            {
                foreach (var name in names)
                {
                    var nameError = ValidateNewName(name);
                    if (nameError != null) return Error(400, nameError);

                    var target = Path.Combine(dirFull, name);
                    if (File.Exists(target))
                    {
                        entries.Add(new ZipEntry(target, name));
                    }
                    else if (Directory.Exists(target))
                    {
                        singleFolder = names.Count == 1;
                        CollectZipEntries(target, name, entries, http.RequestAborted);
                    }
                    else
                    {
                        return Error(404, $"“{name}”不存在或已被移动");
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                return Error(403, "没有权限读取所选项目");
            }
            catch (IOException ex)
            {
                return Error(500, $"打包失败：{ex.Message}");
            }

            string zipName;
            if (singleFolder)
                zipName = names[0] + ".zip";
            else if (dirNormalized.Length == 0)
                zipName = SanitizeFileName(_share.Name) + ".zip";
            else
                zipName = dirNormalized.Split('/')[^1] + ".zip";

            return BuildZipResult(http, entries, zipName);
        }

        // ---------- ZIP 构建 ----------

        private IResult BuildZipResult(HttpContext http, List<ZipEntry> entries, string zipName)
        {
            http.Response.Headers.CacheControl = "no-store";
            var cancellationToken = http.RequestAborted;
            return Results.Stream(
                output => WriteZipAsync(output, entries, cancellationToken),
                "application/zip",
                zipName);
        }

        private static async Task WriteZipAsync(Stream output, List<ZipEntry> entries, CancellationToken cancellationToken)
        {
            ZipArchive? archive = null;
            var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);

            try
            {
                // 响应流不可 seek，使用 Create 模式顺序写出；NoCompression 避免占用 CPU，适合局域网直传
                archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);

                foreach (var item in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var entry = archive.CreateEntry(item.EntryName, CompressionLevel.NoCompression);
                    try
                    {
                        entry.LastWriteTime = new DateTimeOffset(File.GetLastWriteTimeUtc(item.FullPath));
                    }
                    catch
                    {
                        // 忽略时间戳读取失败
                    }

                    await using var source = new FileStream(
                        item.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                        CopyBufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await using var destination = entry.Open();

                    int read;
                    while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
                if (archive != null)
                {
                    try { archive.Dispose(); } catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { /* 客户端中断 */ }
                }
            }
        }

        private static void CollectZipEntries(string directory, string entryPrefix, List<ZipEntry> entries, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var info in new DirectoryInfo(directory).EnumerateFileSystemInfos("*", ZipOptions))
            {
                if (IsTempName(info.Name)) continue;

                var entryName = entryPrefix.Length == 0 ? info.Name : entryPrefix + "/" + info.Name;
                if (info is DirectoryInfo subDirectory)
                {
                    CollectZipEntries(subDirectory.FullName, entryName, entries, cancellationToken);
                }
                else if (info is FileInfo file)
                {
                    entries.Add(new ZipEntry(file.FullName, entryName));
                }
            }
        }

        private sealed record ZipEntry(string FullPath, string EntryName);

        // ---------- 路径解析与安全校验 ----------

        private static string NormalizeRoot(string rootPath)
        {
            var full = Path.GetFullPath(rootPath);
            var trimmed = full.TrimEnd(Separators);
            if (trimmed.Length == 0) return Path.DirectorySeparatorChar.ToString(); // Unix 根目录 /
            if (trimmed.EndsWith(':')) trimmed += Path.DirectorySeparatorChar; // 盘符根目录，如 C:\
            return trimmed;
        }

        private bool IsWithinRoot(string fullPath)
        {
            return fullPath.Equals(_rootFull, PathComparison)
                || fullPath.StartsWith(_rootPrefix, PathComparison);
        }

        /// <summary>
        /// 把前端传来的相对路径（使用 / 分隔）解析为根目录内的绝对路径。
        /// 拒绝 ..、非法字符、ADS 冒号、盘符、保留临时文件以及任何符号链接/目录联接。
        /// </summary>
        private bool TryResolve(string? relative, out string fullPath, out string normalized, out IResult? error)
        {
            fullPath = _rootFull;
            normalized = string.Empty;
            error = null;

            if (!string.IsNullOrWhiteSpace(relative))
            {
                var raw = relative.Replace('\\', '/');
                var parts = raw.Split('/', StringSplitOptions.RemoveEmptyEntries);
                var segments = new List<string>(parts.Length);

                foreach (var part in parts)
                {
                    if (part is "." or ".."
                        || part.EndsWith('.') || part.EndsWith(' ')
                        || part.IndexOfAny(InvalidNameChars) >= 0)
                    {
                        error = Error(400, "非法路径");
                        return false;
                    }

                    segments.Add(part);
                }

                normalized = string.Join('/', segments);

                if (segments.Count > 0)
                {
                    var combined = Path.Combine(new[] { _rootFull }.Concat(segments).ToArray());
                    fullPath = Path.GetFullPath(combined);
                }
            }

            if (!IsWithinRoot(fullPath))
            {
                error = Error(400, "非法路径");
                return false;
            }

            if (normalized.Length > 0 && normalized.Split('/').Any(IsTempName))
            {
                error = Error(404, "文件不存在");
                return false;
            }

            if (HasReparsePoint(fullPath))
            {
                error = Error(403, "不支持访问符号链接或目录联接");
                return false;
            }

            return true;
        }

        /// <summary>检查根目录之下的路径分量是否存在符号链接/目录联接，防止通过链接逃逸出共享目录。</summary>
        private bool HasReparsePoint(string fullPath)
        {
            if (fullPath.Equals(_rootFull, PathComparison)) return false;

            string relative;
            try
            {
                relative = Path.GetRelativePath(_rootFull, fullPath);
            }
            catch
            {
                return true;
            }

            if (relative == ".."
                || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || Path.IsPathRooted(relative))
            {
                return true;
            }

            var current = _rootFull;
            foreach (var part in relative.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                try
                {
                    if (IsReparsePoint(current)) return true;
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or IOException)
                {
                    break; // 路径尚不存在（例如上传目标），无需继续检查
                }
                catch (UnauthorizedAccessException)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsReparsePoint(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool ContainsReparsePointRecursive(string directory)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = false,
                ReturnSpecialDirectories = false,
                AttributesToSkip = 0
            };

            foreach (var info in new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options))
            {
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return true;
            }

            return false;
        }

        private static bool IsTempName(string name)
        {
            return name.StartsWith(TempPrefix, StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
        }

        private static string? ValidateNewName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "名称不能为空";
            if (name.Length > 255) return "名称过长（最多 255 个字符）";
            if (name is "." or "..") return "名称不合法";
            if (name.EndsWith('.') || name.EndsWith(' ')) return "名称不能以句点或空格结尾";
            if (name.IndexOfAny(InvalidNameChars) >= 0)
                return "名称包含非法字符（不能包含 \\ / : * ? \" < > |）";
            if (IsReservedDeviceName(name)) return "该名称为 Windows 保留名称，请更换";
            return null;
        }

        private static bool IsReservedDeviceName(string name)
        {
            var dot = name.IndexOf('.');
            var stem = (dot >= 0 ? name[..dot] : name).TrimEnd();
            var upper = stem.ToUpperInvariant();

            if (upper is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return true;

            return upper.Length == 4
                && (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal))
                && upper[3] is >= '1' and <= '9';
        }

        private static string MoveToUniqueName(string dirFull, string name, string tempPath)
        {
            // 没有同名冲突时优先保留原始文件名
            var original = Path.Combine(dirFull, name);
            if (!File.Exists(original) && !Directory.Exists(original))
            {
                try
                {
                    File.Move(tempPath, original, overwrite: false);
                    return name;
                }
                catch (IOException) when (File.Exists(original) || Directory.Exists(original))
                {
                    // 并发上传抢先占用了原名，继续尝试编号
                }
            }

            var ext = Path.GetExtension(name);
            var stem = name[..^ext.Length];
            if (string.IsNullOrEmpty(stem))
            {
                // 以点开头的文件（如 .env）：整体当作文件名
                stem = name;
                ext = string.Empty;
            }

            for (var i = 1; i <= 9999; i++)
            {
                var candidate = $"{stem} ({i}){ext}";
                var dest = Path.Combine(dirFull, candidate);
                if (File.Exists(dest) || Directory.Exists(dest)) continue;

                try
                {
                    File.Move(tempPath, dest, overwrite: false);
                    return candidate;
                }
                catch (IOException) when (File.Exists(dest) || Directory.Exists(dest))
                {
                    // 并发上传同名文件，继续尝试下一个编号
                }
            }

            var fallback = $"{stem} ({Guid.NewGuid():N}){ext}";
            File.Move(tempPath, Path.Combine(dirFull, fallback), overwrite: false);
            return fallback;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // 忽略清理失败
            }
        }

        // ---------- 文件响应与 MIME ----------

        private static IResult BuildFileResult(string fullPath, string? downloadName, string? contentType = null)
        {
            var info = new FileInfo(fullPath);
            var lastModified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
            var etag = new EntityTagHeaderValue($"\"{info.Length:x}-{info.LastWriteTimeUtc.Ticks:x}\"");
            var mime = contentType ?? GetContentType(fullPath);

            return Results.File(
                fullPath,
                mime,
                downloadName,
                enableRangeProcessing: true,
                lastModified: lastModified,
                entityTag: etag);
        }

        private static string GetContentType(string path)
        {
            var ext = Path.GetExtension(path);
            return MimeTypes.TryGetValue(ext, out var mime) ? mime : "application/octet-stream";
        }

        private static string? GetPreviewContentType(string path)
        {
            var ext = Path.GetExtension(path);
            if (ext.Length == 0) return null;

            if (ImageExtensions.Contains(ext)) return ext.ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".ico" => "image/x-icon",
                _ => "image/" + ext[1..].ToLowerInvariant()
            };

            if (VideoExtensions.Contains(ext)) return ext.ToLowerInvariant() switch
            {
                ".mp4" or ".m4v" => "video/mp4",
                ".webm" => "video/webm",
                ".mov" => "video/quicktime",
                ".ogv" => "video/ogg",
                _ => "application/octet-stream"
            };

            if (AudioExtensions.Contains(ext)) return ext.ToLowerInvariant() switch
            {
                ".mp3" => "audio/mpeg",
                ".wav" => "audio/wav",
                ".ogg" or ".oga" => "audio/ogg",
                ".m4a" => "audio/mp4",
                ".flac" => "audio/flac",
                ".aac" => "audio/aac",
                _ => "application/octet-stream"
            };

            if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return "application/pdf";
            if (TextExtensions.Contains(ext)) return "text/plain; charset=utf-8";

            return null;
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = InvalidNameChars;
            var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
            var result = new string(chars).TrimEnd('.', ' ');
            return string.IsNullOrWhiteSpace(result) ? "共享文件" : result;
        }

        // ---------- 请求辅助 ----------

        private static bool HasUiHeader(HttpContext http)
        {
            return string.Equals(http.Request.Headers[UiRequestHeader].ToString(), "1", StringComparison.Ordinal);
        }

        private static async Task<T?> ReadJsonAsync<T>(HttpContext http) where T : class
        {
            if (http.Request.ContentLength is > 256 * 1024) return null;

            try
            {
                return await http.Request.ReadFromJsonAsync<T>(JsonOptions, http.RequestAborted);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or IOException)
            {
                return null;
            }
        }

        private static IResult Error(int statusCode, string message)
        {
            return Results.Json(new { error = message }, statusCode: statusCode);
        }
    }
}
