# sevencat.rapidoc

> 源码与使用文档：[github.com/sevencat/Sevencat.Rapidoc](https://github.com/sevencat/Sevencat.Rapidoc)

在 ASP.NET Core 应用中提供 [RapiDoc](https://rapidocui.com) API 文档页面：面向 OpenAPI 文档的交互式参考页面，并带有可发起请求的控制台。

本库仿照 `RapiDoc.AspNetCore` 实现，支持 .NET 8 及以上；内置 `rapidoc` 发布的所有文件以 **gzip 压缩形式嵌入程序集**（无需随应用附带静态目录），默认界面语言为中文（`zh`），可切换为英文或其他内置语言。

```bash
dotnet add package sevencat.rapidoc
```

```csharp
using SevenCat.RapiDoc;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();

var app = builder.Build();

app.MapOpenApi(); // OpenAPI 文档，默认位于 /openapi/v1.json
app.MapRapiDoc(); // API 文档，默认位于 /apidoc

app.Run();
```

访问 `/apidoc`。页面读取 `MapOpenApi()` 提供的文档，且不从其他站点加载资源：脚本包内嵌在程序集中。

使用 Swashbuckle 或 NSwag 时，把 `SpecUrl` 指向其文档地址：`app.MapRapiDoc(options => options.SpecUrl = "/swagger/v1/swagger.json")`。

## 选项

```csharp
app.MapRapiDoc("/reference", options =>
{
    options.Title = "Pets API";
    options.Attributes["render-style"] = "focused";
    options.Attributes["allow-try"] = false;
    options.Attributes["language"] = "en"; // 默认 zh（中文）
});
```

| 选项 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `UiPath` | `/apidoc` | API 文档页面在应用内的 URL 路径。也是 `MapRapiDoc("/reference")` 的第一个参数 |
| `SpecUrl` | `/openapi/v1.json` | OpenAPI 文档的 URL，页面打开时由浏览器获取。以 `/` 开头的路径属于本应用 |
| `Spec` | | OpenAPI 文档本身：JSON 文本、`JsonNode`，或可序列化为它的对象。内容内联写入页面，浏览器不再发起请求。两者同时设置时显示 `Spec`，`SpecUrl` 作为下载链接 |
| `Title` | 应用名 + " - API Reference" | 页面标题 |
| `Assets` | `RapiDocAssets.Bundled` | `Bundled`：由本应用提供内嵌的 `rapidoc-min.js`。`RapiDocAssets.Cdn`：浏览器从 jsDelivr 加载同一版本，并用 SRI 校验。`RapiDocAssets.FromUrl(url, integrity)`：你自己的 URL |
| `Attributes` | | `<rapi-doc>` 的属性，按名称设置；`render-style`、`renderStyle` 与 `RenderStyle` 是同一个属性。会覆盖本包默认值，值为 `null` 会移除默认属性 |
| `Head` | | 追加到 `<head>` 末尾的 HTML，按原样输出 |
| `Css` | | 追加到 `<style>` 元素中的 CSS，按原样输出 |
| `Lang` | `zh` | 页面语言（`<html lang>`） |
| `Nonce` | | 读取请求的 Content-Security-Policy nonce，并设置到每个 `<script>` 与 `<style>` |
| `PublicUiPath` | | 浏览器看到的 `UiPath`。仅在反向代理剥离前缀且不告知应用时需要 |
| `Enabled` | `true` | 为 `false` 时不映射任何路由 |

这些选项与所有 RapiDoc 集成保持同一组，仅使用 .NET 风格命名。空字符串视为未设置。

> 默认路径是 `/apidoc`（上游为 `/docs`）。三种方式可覆盖，优先级依次为“选项里的值”>“`MapRapiDoc` 第一个参数”>“默认值”：
>
> ```csharp
> app.MapRapiDoc();                         // /apidoc
> app.MapRapiDoc("/docs");                  // /docs
> app.MapRapiDoc(options => options.UiPath = "/reference"); // /reference
> app.MapRapiDoc("/api", options => options.UiPath = "/reference"); // /reference（选项优先）
> ```
>
> 路由组前缀会叠加在路径前面：`app.MapGroup("/internal").MapRapiDoc()` 为 `/internal/apidoc`。`options.UiPath = ""` 视为未设置，回到 `/apidoc`。

## 关于内嵌资源与中文

- 资源放在 `src/SevenCat.RapiDoc/assets/`，由 `npm run pack-assets`（`scripts/pack-assets.mjs`）压缩为 gzip 并输出到 `src/SevenCat.RapiDoc/assets-packed/`，csproj 通过 `EmbeddedResource` 把 `assets-packed/**/*.gz` 内嵌进程序集。运行期 `RapiDocBundle` 读取嵌入资源：
  - 客户端 `Accept-Encoding` 接受 gzip 时直接发送压缩体（`Content-Encoding: gzip`）；
  - 不接受（HTTP/1.0、curl 等）时回退到解压后的明文，不会返回 406；
  - 响应带 `ETag`（取 `integration.json` 的 SRI 哈希）与 `Vary: Accept-Encoding`，支持 `If-None-Match`/`304`。
- 修改 `assets/` 中的 rapidoc 文件后，重新执行 `npm run pack-assets`；`npm run check-assets` 用于检查 `assets-packed/` 是否与 `assets/` 一致。
- RapiDoc 的界面文本由脚本包加载语言包（`lang/<code>.js`，位于 `rapidoc-min.js` 同级目录）。本包默认 `language="zh"`，并在 `/apidoc/lang/zh.js`（默认路径下）提供内嵌的中文语言包；`<html lang>` 也默认 `zh`。支持的其他语言（`en` 为脚本包内置文本，`zh` 内嵌，`de`、`es`、`fr`、`ja`、`pt`、`ru`、`ar` 也已内嵌到本包）通过 `options.Attributes["language"]` 设置；未内嵌的语言包不生成路由，RapiDoc 会显示英文且不会请求它。
- 要在 `MapRapiDoc` 中切换界面语言：`options.Attributes["language"] = "en"`。

## 注意

- `MapRapiDoc` 返回所有端点的路由约定构建器，因此 `app.MapRapiDoc().RequireAuthorization()` 可保护文档；`app.MapGroup("/internal").MapRapiDoc()` 会在 `/internal/apidoc` 提供页面。
- 仅在开发环境提供文档时，可在 `if (app.Environment.IsDevelopment())` 中调用。
- 请求的 `PathBase`（`UsePathBase` 或带转发头的反向代理）与路由组前缀都会体现在页面写入的 URL 中。
- OAuth 登录返回 `{UiPath}/oauth-receiver.html`，由本应用在自身源上提供，即使使用 `RapiDocAssets.Cdn` 也是如此。
- 端点响应 `GET` 与 `HEAD`，不出现在 OpenAPI 文档中。所有响应带 `X-Content-Type-Options: nosniff`。
- 本包内置一个 rapidoc 发布（版本见 `RAPIDOC_VERSION` 与 `integration.json`）；第三方声明文件 `rapidoc-min.js.LICENSE.txt` 与脚本包同目录提供，并随 NuGet 包以 `THIRD-PARTY-NOTICES.txt` 分发。

## 版本

当前版本 `0.1.0`，内置 rapidoc 16.2.0（dist 分支构建，含语言包）。.NET 8 或更高版本。MIT。

需要完整文档（浅色主题、中文界面、自定义路径、内联文档、CDN、反向代理、常见问题等）请访问 [docs/usage.md](https://github.com/sevencat/Sevencat.Rapidoc/blob/main/docs/usage.md)。
