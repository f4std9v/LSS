using System.IO;
using System.Reflection;
using Microsoft.AspNetCore.Http;

namespace LanShareSharp.Services;

/// <summary>内嵌在程序集中的网页资源，发布为单文件时也能直接使用。</summary>
public static class WebAssets
{
    private static readonly Assembly Assembly = typeof(WebAssets).Assembly;

    public static byte[] IndexHtml { get; } = Load("LSS.Web.index.html");
    public static byte[] Css { get; } = Load("LSS.Web.app.css");
    public static byte[] Js { get; } = Load("LSS.Web.app.js");
    public static byte[] Favicon { get; } = Load("LSS.Web.favicon.svg");

    public static IResult Serve(HttpContext http, byte[] content, string contentType)
    {
        http.Response.Headers.CacheControl = "no-cache";
        return Results.Bytes(content, contentType);
    }

    private static byte[] Load(string resourceName)
    {
        using var stream = Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"缺少内嵌网页资源：{resourceName}");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
