using System.Collections.Concurrent;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Net.Http.Headers;

namespace SevenCat.RapiDoc;

/// <summary>为 ASP.NET Core 应用添加 RapiDoc API 文档页面。</summary>
public static class RapiDocEndpointRouteBuilderExtensions
{
    private static readonly string[] Methods = ["GET", "HEAD"];

    // 页面按对外路径与 spec 地址缓存；超过此数量说明键来自请求
    private const int MaxCachedPages = 32;

    /// <summary>
    /// 在 <c>/docs</c>（或 <see cref="RapiDocOptions.UiPath"/>）提供交互式 API 文档，
    /// 并在其下提供 OAuth 回跳页面及 <c>rapidoc-min.js</c>（除非脚本包来自 CDN）。
    /// 页面文本默认中文（<see cref="RapiDocOptions.Lang"/> 为 <c>zh</c>），可用 <see cref="RapiDocOptions.Attributes"/>
    /// 中的 <c>language</c>（如 <c>"en"</c>）切换界面语言。
    /// </summary>
    /// <returns>用于所有这些端点的构建器，例如对其调用 <c>RequireAuthorization()</c>。</returns>
    public static IEndpointConventionBuilder MapRapiDoc(
        this IEndpointRouteBuilder endpoints,
        Action<RapiDocOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var options = new RapiDocOptions();
        configure?.Invoke(options);

        var group = endpoints.MapGroup("");
        if (!options.Enabled) return group;

        // 应用内路径；站点根为空字符串。空选项视为未设置，与契约一致
        var uiPath = RapiDocContract.NormalizePath(
            string.IsNullOrEmpty(options.UiPath) ? RapiDocContract.DefaultUiPath : options.UiPath);
        var spec = SpecNode(options.Spec);
        var specUrl = options.SpecUrl ?? (spec is null ? "/openapi/v1.json" : null);
        var applicationName = endpoints.ServiceProvider.GetService<IHostEnvironment>()?.ApplicationName;
        var title =
            options.Title
            ?? (string.IsNullOrEmpty(applicationName)
                ? RapiDocContract.DefaultTitle
                : $"{applicationName} - {RapiDocContract.DefaultTitle}");
        var attributes = options.Attributes.ToDictionary(pair => AttributeKey(pair.Key), pair => pair.Value);
        // RapiDoc 只有在设置了 language 属性时才加载语言包；默认语言是中文，故未显式设置时补上 language="zh"
        if (!attributes.ContainsKey("language") && RapiDocContract.DefaultLang != "en")
        {
            attributes["language"] = RapiDocContract.DefaultLang;
        }
        var publicUiPath = string.IsNullOrEmpty(options.PublicUiPath)
            ? null
            : RapiDocContract.NormalizePath(options.PublicUiPath);

        // 每次都构造新对象：JsonNode 只能有一个父节点，且页面路径与 nonce 随请求变化
        JsonObject ContractOptions(string pagePath, string? pageSpecUrl, string? nonce) =>
            new()
            {
                // 契约中站点根为 "/"：空字符串会被当作未设置
                ["uiPath"] = pagePath.Length == 0 ? "/" : pagePath,
                ["specUrl"] = pageSpecUrl,
                ["spec"] = spec?.DeepClone(),
                ["title"] = title,
                ["assets"] = AssetsNode(options.Assets),
                ["manifest"] = options.Assets.Kind == "cdn" ? RapiDocBundle.Manifest.DeepClone() : null,
                ["options"] = JsonSerializer.SerializeToNode(attributes),
                ["head"] = options.Head,
                ["css"] = options.Css,
                ["lang"] = options.Lang,
                ["nonce"] = nonce,
            };

        // 在应用启动时就校验选项，而不是等到第一个请求。与上游一致：页面语言不是英文时语言包是一次额外请求，
        // 但本包只内嵌了部分语言包，未内嵌的包不生成路由（RapiDoc 显示英文且不会请求它）
        var routes = RapiDocContract.EmbedRoutes(ContractOptions(uiPath, specUrl, null))
            .Where(route => route.Kind != "file" || !route.File!.StartsWith("lang/", StringComparison.Ordinal) || RapiDocBundle.Exists(route.File))
            .ToList();
        RapiDocContract.ToAttributes(ContractOptions(uiPath, specUrl, null));

        foreach (var route in routes)
        {
            if (route.Kind == "file")
            {
                var file = RapiDocBundle.File(route.File!);
                group.MapMethods(route.Path, Methods, context => WriteFile(context, file));
                continue;
            }

            // 每个路由一份缓存：宿主页面与 OAuth 回跳页面共享键
            var pages = new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);

            // 本路由中页面路径之后的片段：宿主页面为 ""，另一个为 "/oauth-receiver.html"
            var suffix = route.Kind == "page" ? "" : route.Path[uiPath.Length..];
            group.MapMethods(
                route.Path.Length == 0 ? "/" : route.Path,
                Methods,
                context =>
                {
                    var request = context.Request;
                    // PathBase 与路由组前缀都是浏览器实际使用的 URL 的一部分
                    var requested = (request.PathBase.Value + request.Path.Value).TrimEnd('/');
                    var pagePath =
                        publicUiPath
                        ?? (requested.EndsWith(suffix, StringComparison.Ordinal) ? requested[..^suffix.Length] : uiPath);
                    var pageSpecUrl =
                        specUrl is not null && specUrl.StartsWith('/') && !specUrl.StartsWith("//", StringComparison.Ordinal)
                            ? request.PathBase.Value + specUrl
                            : specUrl;
                    var nonce = options.Nonce?.Invoke(context);

                    byte[] Render()
                    {
                        var contractOptions = ContractOptions(pagePath, pageSpecUrl, nonce);
                        return Encoding.UTF8.GetBytes(
                            route.Kind == "page"
                                ? RapiDocContract.RenderHostPage(contractOptions)
                                : RapiDocContract.RenderOAuthReceiverPage(contractOptions));
                    }

                    byte[] body;
                    var key = $"{pagePath}\n{pageSpecUrl}";
                    if (!string.IsNullOrEmpty(nonce))
                    {
                        body = Render();
                    }
                    else if (!pages.TryGetValue(key, out body!))
                    {
                        body = Render();
                        if (pages.Count < MaxCachedPages) pages.TryAdd(key, body);
                    }

                    context.Response.Headers.CacheControl = "no-cache";
                    context.Response.Headers.XContentTypeOptions = "nosniff";
                    return WriteBody(context, body, route.ContentType);
                });
        }

        // 文档自身的路由不应出现在它展示的 OpenAPI 文档中
        group.ExcludeFromDescription();
        return group;
    }

    /// <summary>在 <paramref name="uiPath"/> 提供 API 文档。</summary>
    public static IEndpointConventionBuilder MapRapiDoc(
        this IEndpointRouteBuilder endpoints,
        string uiPath,
        Action<RapiDocOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(uiPath);
        return endpoints.MapRapiDoc(options =>
        {
            options.UiPath = uiPath;
            configure?.Invoke(options);
        });
    }

    /// <summary>
    /// 写出文件：客户端接受 gzip 时直接发送预压缩的压缩体，否则发送解压后的明文（HTTP/1.0、curl、旧客户端也能打开）。
    /// 文件路径不含版本号，因此浏览器每次都会询问，构建未变时返回 304。
    /// </summary>
    private static Task WriteFile(HttpContext context, RapiDocAsset file)
    {
        var headers = context.Response.Headers;
        headers.ETag = file.ETag;
        headers.CacheControl = "no-cache";
        headers.XContentTypeOptions = "nosniff";
        if (ETagMatches(context.Request.Headers.IfNoneMatch, file.ETag))
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            return Task.CompletedTask;
        }

        var gzip = AcceptsGzip(context.Request.Headers.AcceptEncoding.ToString());
        if (gzip)
        {
            headers.ContentEncoding = "gzip";
        }
        headers.Vary = "Accept-Encoding";
        return WriteBody(context, gzip ? file.Gzip : file.Plain, file.ContentType);
    }

    /// <summary>解析 Accept-Encoding：判断 gzip 是否可接受（<c>q=0</c> 视为拒绝，<c>*</c> 视为接受）。</summary>
    private static bool AcceptsGzip(string header)
    {
        if (header.Length == 0) return false;
        var wildcard = false;
        foreach (var item in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = item.IndexOf(';');
            var name = separator < 0 ? item : item[..separator].Trim();
            var rejected = separator >= 0 && item[separator..].Contains("q=0", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(name, "gzip", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "x-gzip", StringComparison.OrdinalIgnoreCase))
            {
                return !rejected;
            }
            if (name == "*" && !rejected) wildcard = true;
        }
        return wildcard;
    }

    /// <summary>If-None-Match 命中时返回 true：支持逗号列表、弱校验器（W/）与 <c>*</c>。</summary>
    private static bool ETagMatches(Microsoft.Extensions.Primitives.StringValues ifNoneMatch, string etag)
    {
        var tag = etag.StartsWith("W/", StringComparison.Ordinal) ? etag[2..] : etag;
        foreach (var value in ifNoneMatch)
        {
            if (value is null) continue;
            foreach (var item in value.Split(','))
            {
                var candidate = item.Trim();
                if (candidate.StartsWith("W/", StringComparison.Ordinal)) candidate = candidate[2..];
                if (candidate == tag || candidate == "*") return true;
            }
        }
        return false;
    }

    private static Task WriteBody(HttpContext context, byte[] body, string contentType)
    {
        context.Response.ContentType = contentType;
        context.Response.ContentLength = body.Length;
        return HttpMethods.IsHead(context.Request.Method)
            ? Task.CompletedTask
            : context.Response.Body.WriteAsync(body).AsTask();
    }

    private static JsonNode? SpecNode(object? spec) =>
        spec switch
        {
            null => null,
            string text => JsonNode.Parse(text),
            JsonNode node => node.DeepClone(),
            _ => JsonSerializer.SerializeToNode(spec),
        };

    private static JsonNode AssetsNode(RapiDocAssets assets) =>
        assets.Kind == "custom"
            ? new JsonObject { ["scriptUrl"] = assets.ScriptUrl, ["integrity"] = assets.Integrity }
            : JsonValue.Create(assets.Kind);

    /// <summary>也接受 .NET 命名：<c>RenderStyle</c> 即 <c>renderStyle</c>，即契约接受的形式。</summary>
    private static string AttributeKey(string key) =>
        key.Length > 0 && char.IsAsciiLetterUpper(key[0]) ? char.ToLowerInvariant(key[0]) + key[1..] : key;
}

/// <summary>本包内置的 rapidoc 发布：脚本包、声明文件与 integration.json。文件以 gzip 形式嵌入程序集。</summary>
internal static class RapiDocBundle
{
    private const string ResourcePrefix = "SevenCat.RapiDoc.Assets.";

    private static readonly ConcurrentDictionary<string, RapiDocAsset> Files = new(StringComparer.Ordinal);
    private static readonly Assembly Assembly = typeof(RapiDocBundle).Assembly;

    private static readonly Lazy<JsonObject> LazyManifest = new(
        () => JsonNode.Parse(ReadPlain("integration.json"))!.AsObject());

    internal static JsonObject Manifest => LazyManifest.Value;

    /// <summary>本包内置的 rapidoc 版本。</summary>
    internal static string Version => Manifest["version"]!.GetValue<string>();

    /// <summary>某个文件的资源名；<c>lang/zh.js</c> 对应 <c>SevenCat.RapiDoc.Assets.lang.zh.js.gz</c>。</summary>
    internal static bool Exists(string name) => Assembly.GetManifestResourceInfo(ResourceName(name)) is not null;

    internal static RapiDocAsset File(string name) =>
        Files.GetOrAdd(name, static file =>
        {
            var resource = ResourceName(file);
            using var stream = Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"RapiDoc: {file} is missing from the SevenCat.RapiDoc assembly ({resource})");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var gzip = buffer.ToArray();
            var plain = Decompress(gzip);
            // SRI 哈希描述的是文件内容，因此也是 ETag；只取 gzip 不能作为内容标识
            var integrity = (Manifest["files"]?[file] as JsonObject)?["integrity"]?.GetValue<string>();
            var etag = new EntityTagHeaderValue($"\"{integrity ?? ContentHash(plain)}\"").ToString();
            var contentType = (Manifest["files"]?[file] as JsonObject)?["contentType"]?.GetValue<string>()
                ?? (file.EndsWith(".txt", StringComparison.Ordinal) ? "text/plain; charset=utf-8" : "text/javascript; charset=utf-8");
            return new RapiDocAsset(file, contentType, plain, gzip, etag);
        });

    private static string ContentHash(byte[] content) =>
        "sha384-" + Convert.ToBase64String(System.Security.Cryptography.SHA384.HashData(content));

    private static string ResourceName(string name) => ResourcePrefix + name.Replace('/', '.').Replace('\\', '.') + ".gz";

    private static byte[] ReadPlain(string name)
    {
        using var stream = Assembly.GetManifestResourceStream(ResourceName(name))
            ?? throw new InvalidOperationException($"RapiDoc: {name} is missing from the SevenCat.RapiDoc assembly");
        using var buffer = new MemoryStream();
        using (var gunzip = new GZipStream(stream, CompressionMode.Decompress))
        {
            gunzip.CopyTo(buffer);
        }
        return buffer.ToArray();
    }

    private static byte[] Decompress(byte[] gzip)
    {
        using var input = new MemoryStream(gzip);
        using var gunzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        gunzip.CopyTo(output);
        return output.ToArray();
    }
}
