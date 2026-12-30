// 在真实应用（内存测试服务器）中检验 MapRapiDoc。

using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace SevenCat.RapiDoc.Tests;

public class EndpointTests
{
    private static async Task<HttpClient> Start(Action<WebApplication> map)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = "Pets" });
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        map(app);
        await app.StartAsync();
        return app.GetTestClient();
    }

    /// <summary>不带 Accept-Encoding 的请求：测试客户端默认不会要求 gzip。</summary>
    private static HttpRequestMessage Request(HttpMethod method, string path, string? acceptEncoding = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (acceptEncoding is not null) request.Headers.TryAddWithoutValidation("Accept-Encoding", acceptEncoding);
        return request;
    }

    private static async Task<string> ReadDecodedAsync(HttpResponseMessage response)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync();
        var encoding = response.Content.Headers.ContentEncoding;
        if (encoding.Contains("gzip"))
        {
            using var input = new MemoryStream(bytes);
            using var gunzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gunzip.CopyTo(output);
            bytes = output.ToArray();
        }
        return Encoding.UTF8.GetString(bytes);
    }

    [Fact]
    public async Task ServesThePageTheBundleTheLanguagePackAndTheOAuthReturnPage()
    {
        var client = await Start(app => app.MapRapiDoc());

        var page = await client.GetAsync("/apidoc");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html; charset=utf-8", page.Content.Headers.ContentType?.ToString());
        Assert.Equal("no-cache", page.Headers.CacheControl?.ToString());
        var html = await page.Content.ReadAsStringAsync();
        // 默认中文页面语言，标题仍为 API Reference
        Assert.Contains("<html lang=\"zh\">", html);
        Assert.Contains("<title>Pets - API Reference</title>", html);
        Assert.Contains("spec-url=\"/openapi/v1.json\"", html);
        Assert.Contains("oauth-receiver=\"/apidoc/oauth-receiver.html\"", html);
        Assert.Contains("<script type=\"module\" src=\"/apidoc/rapidoc-min.js\"></script>", html);
        Assert.Equal(html, await client.GetStringAsync("/apidoc/"));

        var receiver = await client.GetStringAsync("/apidoc/oauth-receiver.html");
        Assert.Contains("<html lang=\"zh\">", receiver);
        Assert.Contains("<oauth-receiver></oauth-receiver>", receiver);

        // 默认页面语言为 zh 时，语言包路由也一并提供
        var language = await client.GetAsync("/apidoc/lang/zh.js");
        Assert.Equal("text/javascript; charset=utf-8", language.Content.Headers.ContentType?.ToString());
        // 语言包为压缩产物，中文以 \u 转义保存：copy 即 "复制" (U+590D U+5236)
        Assert.Contains("copy:\"\\u590D\\u5236\"", await ReadDecodedAsync(language));

        var script = await client.GetAsync("/apidoc/rapidoc-min.js");
        Assert.Equal("text/javascript; charset=utf-8", script.Content.Headers.ContentType?.ToString());
        var scriptText = await ReadDecodedAsync(script);
        Assert.True(scriptText.Length > 100_000);
        Assert.Contains("rapidoc", scriptText);
        var license = await client.GetAsync("/apidoc/rapidoc-min.js.LICENSE.txt");
        Assert.Equal("text/plain; charset=utf-8", license.Content.Headers.ContentType?.ToString());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/apidoc/other.js")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.PostAsync("/apidoc", null)).StatusCode);
    }

    [Fact]
    public async Task ServesGzipToClientsThatAcceptItAndPlainToTheRest()
    {
        var client = await Start(app => app.MapRapiDoc());

        // 客户端支持 gzip：直接发送预压缩的压缩体
        var gzip = await client.SendAsync(Request(HttpMethod.Get, "/apidoc/rapidoc-min.js", "gzip, deflate, br"));
        Assert.Equal(HttpStatusCode.OK, gzip.StatusCode);
        Assert.Equal(["gzip"], gzip.Content.Headers.ContentEncoding);
        Assert.Equal("Accept-Encoding", string.Join(",", gzip.Headers.Vary));
        var gzipBytes = await gzip.Content.ReadAsByteArrayAsync();
        Assert.True(gzip.Content.Headers.ContentLength == gzipBytes.Length);
        using (var input = new MemoryStream(gzipBytes))
        using (var gunzip = new GZipStream(input, CompressionMode.Decompress))
        using (var output = new MemoryStream())
        {
            gunzip.CopyTo(output);
            Assert.True(output.Length > 100_000);
        }

        // 不接受 gzip：发送解压后的明文，内容与压缩体解压后一致
        var plain = await client.SendAsync(Request(HttpMethod.Get, "/apidoc/rapidoc-min.js", "identity"));
        Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
        Assert.Empty(plain.Content.Headers.ContentEncoding);
        Assert.Equal("Accept-Encoding", string.Join(",", plain.Headers.Vary));
        var plainText = await plain.Content.ReadAsStringAsync();
        Assert.Equal(plainText, await ReadDecodedAsync(gzip));

        // q=0 视为拒绝 gzip；* 视为接受
        var rejected = await client.SendAsync(Request(HttpMethod.Get, "/apidoc/rapidoc-min.js", "gzip;q=0, identity"));
        Assert.Empty(rejected.Content.Headers.ContentEncoding);
        var wildcard = await client.SendAsync(Request(HttpMethod.Get, "/apidoc/rapidoc-min.js", "*"));
        Assert.Equal(["gzip"], wildcard.Content.Headers.ContentEncoding);

        // 没有 Accept-Encoding 头（HTTP/1.0、curl）时回退明文
        var bare = await client.SendAsync(Request(HttpMethod.Get, "/apidoc/rapidoc-min.js"));
        Assert.Empty(bare.Content.Headers.ContentEncoding);
        Assert.Equal(plainText, await bare.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AnswersHeadAndIfNoneMatch()
    {
        var client = await Start(app => app.MapRapiDoc());

        var head = await client.SendAsync(Request(HttpMethod.Head, "/apidoc/rapidoc-min.js"));
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.True(head.Content.Headers.ContentLength > 100_000);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync());
        var etag = head.Headers.ETag!;
        Assert.StartsWith("\"sha384-", etag.Tag);
        // 浏览器每次都会询问，构建未变时返回 304
        Assert.Equal("no-cache", head.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", head.Headers.GetValues("X-Content-Type-Options").Single());

        foreach (var header in new[] { etag.Tag, "W/" + etag.Tag, "\"other\", W/" + etag.Tag + " , \"more\"", "*" })
        {
            var again = Request(HttpMethod.Get, "/apidoc/rapidoc-min.js");
            again.Headers.TryAddWithoutValidation("If-None-Match", header);
            var notModified = await client.SendAsync(again);
            Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
            Assert.Empty(await notModified.Content.ReadAsByteArrayAsync());
            Assert.Equal(etag.Tag, notModified.Headers.ETag?.Tag);
        }
        foreach (var header in new[] { "\"other\"", "W/\"other\", \"more\"" })
        {
            var other = Request(HttpMethod.Get, "/apidoc/rapidoc-min.js");
            other.Headers.TryAddWithoutValidation("If-None-Match", header);
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(other)).StatusCode);
        }
        Assert.Equal("nosniff", (await client.GetAsync("/apidoc")).Headers.GetValues("X-Content-Type-Options").Single());

        // 语言包同样支持 ETag 与 304
        var languageHead = await client.SendAsync(Request(HttpMethod.Head, "/apidoc/lang/zh.js"));
        Assert.Equal(HttpStatusCode.OK, languageHead.StatusCode);
        var languageEtag = languageHead.Headers.ETag!;
        Assert.StartsWith("\"sha384-", languageEtag.Tag);
        var languageAgain = Request(HttpMethod.Get, "/apidoc/lang/zh.js");
        languageAgain.Headers.TryAddWithoutValidation("If-None-Match", languageEtag.Tag);
        Assert.Equal(HttpStatusCode.NotModified, (await client.SendAsync(languageAgain)).StatusCode);

        var pageHead = await client.SendAsync(Request(HttpMethod.Head, "/apidoc"));
        Assert.Equal(HttpStatusCode.OK, pageHead.StatusCode);
        Assert.Empty(await pageHead.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task TakesOptionsInDotNetNaming()
    {
        var client = await Start(app =>
            app.MapRapiDoc("/reference", options =>
            {
                options.SpecUrl = "https://example.com/openapi.yaml";
                options.Title = "Pets <API>";
                options.Lang = "fr";
                options.Css = "rapi-doc{--x:1}";
                options.Head = "<meta name=\"robots\" content=\"noindex\">";
                options.Attributes["RenderStyle"] = "focused";
                options.Attributes["allowTry"] = false;
                options.Attributes["schema-expand-level"] = 2;
                options.Attributes["oauth-receiver"] = null;
                options.Nonce = context => context.Request.Headers["x-nonce"].ToString();
            }));

        var request = Request(HttpMethod.Get, "/reference");
        request.Headers.Add("x-nonce", "abc");
        var html = await (await client.SendAsync(request)).Content.ReadAsStringAsync();
        Assert.Contains("<html lang=\"fr\">", html);
        Assert.Contains("<title>Pets &lt;API&gt;</title>", html);
        Assert.Contains("<style nonce=\"abc\">rapi-doc{--x:1}</style>", html);
        Assert.Contains("src=\"/reference/rapidoc-min.js\" nonce=\"abc\"></script>", html);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\">", html);
        // 属性按名称排序；本包默认带上 language="zh"，故位于 allow-try 与 render-style 之间
        Assert.Contains(
            "      allow-try=\"false\"\n      language=\"zh\"\n      render-style=\"focused\"\n      schema-expand-level=\"2\"\n      spec-url=\"https://example.com/openapi.yaml\"\n",
            html);
        Assert.DoesNotContain("oauth-receiver=", html);
        Assert.DoesNotContain("nonce", await client.GetStringAsync("/reference"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/apidoc")).StatusCode);

        // 页面语言为 fr 但为自定义加载方式时，语言包路由不会自动出现；这里只验证契约的 language 路由
        var zh = await Start(app => app.MapRapiDoc(options => options.Attributes["Language"] = "zh-CN"));
        Assert.Equal(HttpStatusCode.OK, (await zh.GetAsync("/apidoc/lang/zh.js")).StatusCode);
        var english = await Start(app => app.MapRapiDoc(options => options.Attributes["language"] = "en-GB"));
        Assert.Equal(HttpStatusCode.NotFound, (await english.GetAsync("/apidoc/lang/en.js")).StatusCode);
        // 未知语言代码的包不内嵌：不提供路由，RapiDoc 显示英文
        var unknown = await Start(app => app.MapRapiDoc(options => options.Attributes["language"] = "xx"));
        Assert.Equal(HttpStatusCode.NotFound, (await unknown.GetAsync("/apidoc/lang/xx.js")).StatusCode);
    }

    [Fact]
    public async Task WritesTheSpecIntoThePage()
    {
        var document = new JsonObject
        {
            ["openapi"] = "3.1.0",
            ["info"] = new JsonObject { ["title"] = "Inline </script>", ["version"] = "1" },
            ["paths"] = new JsonObject(),
        };
        const string inline = "{\"openapi\":\"3.1.0\",\"info\":{\"title\":\"Inline \\u003c/script\\u003e\",\"version\":\"1\"},\"paths\":{}}";

        foreach (var spec in new object[] { document, document.ToJsonString(), new { openapi = "3.1.0", info = new { title = "Inline </script>", version = "1" }, paths = new { } } })
        {
            var client = await Start(app => app.MapRapiDoc(options => options.Spec = spec));
            var html = await client.GetStringAsync("/apidoc");
            Assert.Contains($"<script type=\"application/json\" slot=\"rapidoc-spec\">{inline}</script>", html);
            Assert.DoesNotContain("spec-url", html); // 只有没有内联文档时才使用默认地址
        }
    }

    [Fact]
    public async Task LoadsTheBundleFromACdnOrAUrlOfYourOwn()
    {
        var cdn = await Start(app => app.MapRapiDoc(options => options.Assets = RapiDocAssets.Cdn));
        var html = await cdn.GetStringAsync("/apidoc");
        Assert.Matches(
            "<script type=\"module\" src=\"https://cdn\\.jsdelivr\\.net/npm/rapidoc@[0-9.]+/dist/rapidoc-min\\.js\" integrity=\"sha384-[^\"]+\" crossorigin=\"anonymous\"></script>",
            html);
        Assert.Equal(HttpStatusCode.NotFound, (await cdn.GetAsync("/apidoc/rapidoc-min.js")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cdn.GetAsync("/apidoc/lang/zh.js")).StatusCode);
        Assert.Contains("cdn.jsdelivr.net", await cdn.GetStringAsync("/apidoc/oauth-receiver.html"));

        var custom = await Start(app =>
            app.MapRapiDoc(options => options.Assets = RapiDocAssets.FromUrl("/static/rapidoc.js", "sha384-abc")));
        Assert.Contains(
            "src=\"/static/rapidoc.js\" integrity=\"sha384-abc\" crossorigin=\"anonymous\"",
            await custom.GetStringAsync("/apidoc"));
    }

    [Fact]
    public async Task FollowsThePathBaseAndARouteGroup()
    {
        var client = await Start(app =>
        {
            app.UsePathBase("/gateway");
            app.UseRouting();
            app.MapGroup("/internal").MapRapiDoc();
            app.MapRapiDoc("/", options => options.PublicUiPath = "/public/");
        });

        var html = await client.GetStringAsync("/gateway/internal/apidoc");
        Assert.Contains("src=\"/gateway/internal/apidoc/rapidoc-min.js\"", html);
        Assert.Contains("oauth-receiver=\"/gateway/internal/apidoc/oauth-receiver.html\"", html);
        Assert.Contains("spec-url=\"/gateway/openapi/v1.json\"", html);
        Assert.Contains(
            "src=\"/gateway/internal/apidoc/rapidoc-min.js\"",
            await client.GetStringAsync("/gateway/internal/apidoc/oauth-receiver.html"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/gateway/internal/apidoc/rapidoc-min.js")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/gateway/internal/apidoc/lang/zh.js")).StatusCode);

        // 不带前缀时同一个应用也能应答，使用自己的 URL
        Assert.Contains("src=\"/internal/apidoc/rapidoc-min.js\"", await client.GetStringAsync("/internal/apidoc"));

        // 站点根，位于应用无法感知的反向代理之后
        var root = await client.GetStringAsync("/");
        Assert.Contains("src=\"/public/rapidoc-min.js\"", root);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/rapidoc-min.js")).StatusCode);
    }

    [Fact]
    public async Task ServesAtTheSiteRootAndTakesAnEmptyOptionAsAnAbsentOne()
    {
        var root = await Start(app => app.MapRapiDoc("/"));
        var html = await root.GetStringAsync("/");
        Assert.Contains("src=\"/rapidoc-min.js\"", html);
        Assert.Contains("oauth-receiver=\"/oauth-receiver.html\"", html);
        Assert.Contains("src=\"/rapidoc-min.js\"", await root.GetStringAsync("/oauth-receiver.html"));
        Assert.Equal(HttpStatusCode.OK, (await root.GetAsync("/lang/zh.js")).StatusCode);

        var empty = await Start(app => app.MapRapiDoc(options =>
        {
            options.UiPath = "";
            options.PublicUiPath = "";
            options.Lang = "";
        }));
        var page = await empty.GetStringAsync("/apidoc");
        Assert.Contains("<html lang=\"zh\">", page);
        Assert.Contains("src=\"/apidoc/rapidoc-min.js\"", page);
    }

    [Fact]
    public async Task MapsNothingWhenDisabledAndTakesEndpointConventions()
    {
        var disabled = await Start(app => app.MapRapiDoc(options => options.Enabled = false));
        Assert.Equal(HttpStatusCode.NotFound, (await disabled.GetAsync("/apidoc")).StatusCode);

        EndpointDataSource? endpoints = null;
        var client = await Start(app =>
        {
            app.MapRapiDoc().WithMetadata("marked");
            endpoints = app.Services.GetRequiredService<EndpointDataSource>();
        });
        await client.GetAsync("/apidoc");
        // 页面、OAuth 回跳、脚本包、声明文件与默认的语言包 lang/zh.js
        Assert.Equal(5, endpoints!.Endpoints.Count);
        Assert.All(endpoints.Endpoints, endpoint =>
        {
            Assert.Contains("marked", endpoint.Metadata);
            // 不出现在文档自己展示的 OpenAPI 文档中
            Assert.True(endpoint.Metadata.GetMetadata<IExcludeFromDescriptionMetadata>()?.ExcludeFromDescription);
        });
    }

    [Fact]
    public async Task TakesACustomUiPath()
    {
        // 显式传入路径（第一个参数）
        var custom = await Start(app => app.MapRapiDoc("/docs"));
        var html = await custom.GetStringAsync("/docs");
        Assert.Contains("src=\"/docs/rapidoc-min.js\"", html);
        Assert.Contains("oauth-receiver=\"/docs/oauth-receiver.html\"", html);
        Assert.Equal(HttpStatusCode.OK, (await custom.GetAsync("/docs/rapidoc-min.js")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await custom.GetAsync("/docs/lang/zh.js")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await custom.GetAsync("/apidoc")).StatusCode);

        // 通过选项覆盖路径
        var configured = await Start(app => app.MapRapiDoc(options => options.UiPath = "/api-docs"));
        Assert.Contains("src=\"/api-docs/rapidoc-min.js\"", await configured.GetStringAsync("/api-docs"));
        Assert.Equal(HttpStatusCode.NotFound, (await configured.GetAsync("/apidoc")).StatusCode);

        // 空字符串视为未设置，回到默认路径 /apidoc
        var empty = await Start(app => app.MapRapiDoc(options => options.UiPath = ""));
        Assert.Contains("src=\"/apidoc/rapidoc-min.js\"", await empty.GetStringAsync("/apidoc"));

        // 选项里的 UiPath 优先于 MapRapiDoc 的第一个参数
        var both = await Start(app => app.MapRapiDoc("/ignored", options => options.UiPath = "/reference"));
        Assert.Contains("src=\"/reference/rapidoc-min.js\"", await both.GetStringAsync("/reference"));
        Assert.Equal(HttpStatusCode.NotFound, (await both.GetAsync("/ignored")).StatusCode);
    }

    [Fact]
    public async Task RejectsWrongOptionsWhenTheAppStarts()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => Start(app => app.MapRapiDoc(options => options.Attributes["on click"] = "x")));
        Assert.Throws<ArgumentException>(() => RapiDocAssets.FromUrl(""));
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(
            () => Start(app => app.MapRapiDoc(options => options.Spec = "not json")));
    }
}
