using System.Collections.Specialized;
using Microsoft.AspNetCore.Http;

namespace SevenCat.RapiDoc;

/// <summary>浏览器从哪里加载 RapiDoc 脚本包。</summary>
public sealed class RapiDocAssets
{
    private RapiDocAssets(string kind, string? scriptUrl = null, string? integrity = null)
    {
        Kind = kind;
        ScriptUrl = scriptUrl;
        Integrity = integrity;
    }

    /// <summary>由本应用提供 <c>rapidoc-min.js</c>（内嵌在本程序集中）。默认值。</summary>
    public static RapiDocAssets Bundled { get; } = new("bundled");

    /// <summary>浏览器从 jsDelivr 加载同一版本的脚本包，并用其 SRI 哈希校验。</summary>
    public static RapiDocAssets Cdn { get; } = new("cdn");

    /// <summary>你自己的 URL，可附带 SRI 哈希。</summary>
    public static RapiDocAssets FromUrl(string scriptUrl, string? integrity = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(scriptUrl);
        return new("custom", scriptUrl, integrity);
    }

    internal string Kind { get; }

    internal string? ScriptUrl { get; }

    internal string? Integrity { get; }
}

/// <summary><c>MapRapiDoc</c> 的选项。与所有 RapiDoc 集成保持同一组选项，仅采用 .NET 风格命名。</summary>
public sealed class RapiDocOptions
{
    /// <summary>为 <c>false</c> 时不映射任何路由，例如用于非开发环境。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>API 文档页面在应用内的 URL 路径。默认 <c>/apidoc</c>；可改为任意路径，例如 <c>/docs</c>。</summary>
    public string UiPath { get; set; } = RapiDocContract.DefaultUiPath;

    /// <summary>
    /// 浏览器看到的 <see cref="UiPath"/>。只在反向代理剥离前缀且不告知应用时设置；
    /// 请求的 <c>PathBase</c> 与路由组前缀会自动加上，无需在此重复。
    /// </summary>
    public string? PublicUiPath { get; set; }

    /// <summary>
    /// OpenAPI 文档的 URL，页面打开时由浏览器获取。默认 <c>/openapi/v1.json</c>（即 <c>MapOpenApi()</c> 的位置）。
    /// 以 <c>/</c> 开头的路径属于本应用，请求的 <c>PathBase</c> 会加在其前面。空字符串表示不设置。
    /// </summary>
    public string? SpecUrl { get; set; }

    /// <summary>
    /// OpenAPI 文档本身：JSON 文本、<c>JsonNode</c>，或可序列化为它的对象。内容会内联写入页面，
    /// 浏览器不再发起请求。两者同时设置时显示 <see cref="Spec"/>，<see cref="SpecUrl"/> 作为下载链接。
    /// </summary>
    public object? Spec { get; set; }

    /// <summary>页面标题。默认：应用名 + "API Reference"。</summary>
    public string? Title { get; set; }

    /// <summary>浏览器从哪里加载脚本包。默认 <see cref="RapiDocAssets.Bundled"/>。</summary>
    public RapiDocAssets Assets { get; set; } = RapiDocAssets.Bundled;

    /// <summary>
    /// <c>rapi-doc</c> 的属性，按名称索引：<c>render-style</c>、<c>renderStyle</c> 与 <c>RenderStyle</c>
    /// 表示同一个属性。值为 <c>null</c> 会移除默认值。例如 <c>Language</c> 可设为 <c>"en"</c> 切换界面语言。
    /// </summary>
    public IDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?>(StringComparer.Ordinal);

    /// <summary>追加到 <c>head</c> 末尾的 HTML，按原样输出。</summary>
    public string? Head { get; set; }

    /// <summary>放入 <c>style</c> 元素的 CSS，按原样输出。</summary>
    public string? Css { get; set; }

    /// <summary>页面语言（<c>&lt;html lang&gt;</c>）。默认 <c>zh</c>。</summary>
    public string Lang { get; set; } = RapiDocContract.DefaultLang;

    /// <summary>读取请求的 Content-Security-Policy nonce，并设置到所有 <c>script</c> 与 <c>style</c> 上。</summary>
    public Func<HttpContext, string?>? Nonce { get; set; }
}

/// <summary>一个待提供的文件：解压后的内容、gzip 压缩内容，以及 ETag。</summary>
internal sealed class RapiDocAsset
{
    internal RapiDocAsset(string name, string contentType, byte[] plain, byte[] gzip, string etag)
    {
        Name = name;
        ContentType = contentType;
        Plain = plain;
        Gzip = gzip;
        ETag = etag;
    }

    internal string Name { get; }

    internal string ContentType { get; }

    internal byte[] Plain { get; }

    internal byte[] Gzip { get; }

    internal string ETag { get; }
}
