# SevenCat.RapiDoc 使用文档

SevenCat.RapiDoc 在 ASP.NET Core 应用中提供 [RapiDoc](https://rapidocui.com) API 文档页面：面向 OpenAPI 文档的交互式参考页面，并带有可发起请求的控制台。支持 **.NET 8 及以上**，rapidoc 的脚本包、声明文件、`integration.json` 与语言包都以 **gzip 形式内嵌在程序集中**，部署时无需附带静态目录；界面文本默认中文（`zh`）。

## 目录

1. [安装](#1-安装)
2. [快速开始](#2-快速开始)
3. [搭配不同的 OpenAPI 生成器](#3-搭配不同的-openapi-生成器)
4. [路由路径与自定义前缀](#4-路由路径与自定义前缀)
5. [界面配置：浅色主题、中文、布局](#5-界面配置浅色主题中文布局)
6. [选项参考](#6-选项参考)
7. [内联文档（Spec）](#7-内联文档spec)
8. [资源加载：内嵌、CDN、自定义 URL](#8-资源加载内嵌cdn自定义-url)
9. [自定义样式与 head](#9-自定义样式与-head)
10. [安全：CSP nonce 与授权](#10-安全csp-nonce-与授权)
11. [反向代理与子路径](#11-反向代理与子路径)
12. [OAuth 登录回跳](#12-oauth-登录回跳)
13. [响应头与缓存](#13-响应头与缓存)
14. [内嵌资源与 gzip 机制](#14-内嵌资源与-gzip-机制)
15. [示例项目](#15-示例项目)
16. [开发与测试](#16-开发与测试)
17. [常见问题](#17-常见问题)

---

## 1. 安装

```bash
dotnet add package sevencat.rapidoc
```

或在项目文件中引用：

```xml
<PackageReference Include="sevencat.rapidoc" Version="0.1.0" />
```

要求 .NET 8 或更高版本的 ASP.NET Core 应用（`Microsoft.AspNetCore.App` 共享框架）。

## 2. 快速开始

最小 API 示例：

```csharp
using SevenCat.RapiDoc;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();

var app = builder.Build();

app.MapOpenApi(); // OpenAPI 文档：/openapi/v1.json
app.MapRapiDoc(); // API 文档：/apidoc

app.Run();
```

启动后打开 `http://localhost:<端口>/apidoc`。页面会自动读取 `MapOpenApi()` 提供的文档；所有资源来自程序集内嵌，不会请求第三方站点。

控制器（Controller）应用同样可用：

```csharp
builder.Services.AddControllers();
// ...
app.MapControllers();
app.MapRapiDoc();
```

## 3. 搭配不同的 OpenAPI 生成器

`MapRapiDoc` 只负责文档页面，OpenAPI 文档本身由你选择的方式生成，只需要让页面知道它的地址（`SpecUrl`）：

**.NET 9/10 内置 OpenAPI：**

```csharp
builder.Services.AddOpenApi();
// ...
app.MapOpenApi();
app.MapRapiDoc(); // 默认 SpecUrl 为 /openapi/v1.json
```

**.NET 8（或任何 .NET 版本）使用 Swashbuckle：**

```csharp
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
// ...
app.UseSwagger(); // 文档位于 /swagger/v1/swagger.json
app.MapRapiDoc(options => options.SpecUrl = "/swagger/v1/swagger.json");
```

**NSwag：**

```csharp
app.UseOpenApi(); // 按实际地址
app.MapRapiDoc(options => options.SpecUrl = "/swagger/v1/swagger.json");
```

> 以 `/` 开头的 `SpecUrl` 属于本应用，请求的 `PathBase` 会被自动加在其前面（见[反向代理](#11-反向代理与子路径)）。

## 4. 路由路径与自定义前缀

默认路径是 **`/apidoc`**。三种方式可以覆盖它，优先级从高到低：

```csharp
app.MapRapiDoc();                                          // 默认 /apidoc
app.MapRapiDoc("/docs");                                   // 第一个参数：/docs
app.MapRapiDoc(options => options.UiPath = "/docs");       // 选项：/docs（优先于第一个参数）
app.MapRapiDoc("/ignored", options => options.UiPath = "/reference"); // 选项优先，实际为 /reference
```

- `options.UiPath = ""`（空字符串）视为未设置，回到默认 `/apidoc`。
- 路径可以有任意层级：`/api/v1/docs` 都行；末尾的 `/` 会被规整掉。
- 隐藏前缀叠加：`app.MapGroup("/internal").MapRapiDoc()` 会在 **`/internal/apidoc`** 提供页面（路由组前缀在 `UiPath` 前面）。
- 站点根：`app.MapRapiDoc("/")`。
- 页面、OAuth 回跳页、脚本包、声明文件与语言包都在同一路径之下，例如默认路径下：

| 地址 | 内容 |
| :--- | :--- |
| `/apidoc`（及 `/apidoc/`） | 文档页面 |
| `/apidoc/oauth-receiver.html` | OAuth 登录回跳页 |
| `/apidoc/rapidoc-min.js` | 脚本包（仅 `Assets = Bundled`） |
| `/apidoc/rapidoc-min.js.LICENSE.txt` | 第三方声明 |
| `/apidoc/lang/zh.js` | 语言包（仅 `Assets = Bundled` 且页面语言非英文时） |

`MapRapiDoc` 返回所有端点的路由约定构建器，因此可以统一加授权或元数据：

```csharp
app.MapRapiDoc().RequireAuthorization();
```

## 5. 界面配置：浅色主题、中文、布局

RapiDoc 的外观通过 `<rapi-doc>` 的属性控制，在选项里用 `Attributes` 按名称设置。`renderStyle`、`render-style`、`RenderStyle` 是同一个属性。值可以是字符串、数字、布尔或对象，`null` 表示移除默认属性。

### 中文界面

本包默认就是中文：页面 `<html lang="zh">`，且 `MapRapiDoc` 会在 `Attributes` 未指定 `language` 时自动补上 `language="zh"`（RapiDoc 只有设置了 `language` 属性才会加载语言包，缺省为英文）。

```csharp
app.MapRapiDoc(options =>
{
    options.Lang = "zh";                     // <html lang>，默认值
    options.Attributes["language"] = "zh";   // 界面语言，默认值（本包自动补，可不写）
});
```

- 中文语言包内嵌在 `/apidoc/lang/zh.js`（默认路径下）。
- 切换其他界面语言：`options.Attributes["language"] = "en"`（英文文本内置在脚本包中，不产生语言包路由）；`de`、`es`、`fr`、`ja`、`pt`、`ru`、`ar` 语言包也已内嵌。未内嵌的语言代码不生成路由，RapiDoc 会显示英文且不会请求。
- 只改页面语言（`<html lang>`）而不改界面文本时用 `options.Lang`。
- 覆盖某一条文本文字可以用 `labels`（RapiDoc 的 `labels` 属性，键名是文本名，如 `overview`、`navSearch`，完整清单见内嵌语言包的键，也就是 `src/SevenCat.RapiDoc/assets/lang/zh.js`）：

```csharp
options.Attributes["labels"] = new { overview = "开始", navSearch = "查找" };
```

### 浅色主题

RapiDoc 默认是深色（`color-scheme="dark"`）。浅色主题：

```csharp
app.MapRapiDoc(options =>
{
    options.Attributes["color-scheme"] = "light"; // 浅色调
    options.Attributes["theme"] = "indigo";       // 品牌色：ember、carbon、cobalt、jade、indigo、amber
});
```

`color-scheme` 可选值：

| 值 | 说明 |
| :--- | :--- |
| `dark` | 深色（默认） |
| `light` | 浅色 |
| `system` | 跟随操作系统偏好 |
| `auto` | 跟随宿主页面声明的 CSS `color-scheme`（如 `:root[data-theme='light'] { color-scheme: light }`） |

`theme` 是品牌色预设（每个预设都定义了浅色与深色两套色板），也可以直接填十六进制颜色，如 `options.Attributes["theme"] = "#4f46e5"`；`primary-color` 接受同样的自定义十六进制品牌色。

### 布局

| 属性 | 说明 |
| :--- | :--- |
| `render-style` | `read`（默认：自上而下的阅读页）、`focused`（一次看一个接口，配侧栏）、`view`（可折叠浏览）、`tag`（一次看一个标签的全部操作） |
| `schema-style` | `tree`（树形，默认）或 `table`（表格） |
| `default-schema-tab` | `schema`（默认显示"架构"）或 `example`（默认显示示例） |
| `show-header` | 是否显示顶部导航栏 |
| `fill-request-fields-with-example` | 试用时是否用示例值预填请求字段 |
| `allow-try` | 是否显示试用（发请求）控制台 |
| `try-style` | `inline` 或 `dialog` |
| `show-method-in-nav-bar`、`use-path-in-nav-bar` 等 | 侧栏导航的显示方式 |

完整属性列表见 rapidoc 上游的选项 schema（`rapidoc` 发布包中的 `rapidoc-options.schema.json`）或 https://rapidocui.com/docs/rapidoc/reference/ 。

示例代码：

```csharp
app.MapRapiDoc(options =>
{
    options.Title = "图书管理 API";
    options.Lang = "zh";
    options.Attributes["color-scheme"] = "light";
    options.Attributes["language"] = "zh";
    options.Attributes["theme"] = "indigo";
    options.Attributes["render-style"] = "read";
    options.Attributes["schema-style"] = "tree";
    options.Attributes["default-schema-tab"] = "schema";
    options.Attributes["fill-request-fields-with-example"] = true;
});
```

## 6. 选项参考

`RapiDocOptions` 的选项与 `RapiDoc.AspNetCore`、`@rapidoc/embed` 保持同一组，仅采用 .NET 命名。空字符串视为未设置。

| 选项 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `UiPath` | `string` | `/apidoc` | 页面在应用内的路径；也是 `MapRapiDoc("/xxx")` 第一个参数的目标 |
| `PublicUiPath` | `string?` | | 浏览器看到的 `UiPath`，仅在反向代理剥离前缀且不告知应用时需要 |
| `SpecUrl` | `string?` | `/openapi/v1.json` | OpenAPI 文档地址；页面打开时由浏览器获取。以 `/` 开头属于本应用，自动带 `PathBase` |
| `Spec` | `object?` | | 内联 OpenAPI 文档（JSON 文本、`JsonNode` 或可序列化对象），写入页面，浏览器不再请求 |
| `Title` | `string?` | 应用名 + " - API Reference" | 页面标题 |
| `Assets` | `RapiDocAssets` | `Bundled` | 脚本包来源：`Bundled`（本应用提供内嵌脚本）/ `Cdn`（jsDelivr + SRI）/ `FromUrl(url, integrity?)` |
| `Attributes` | `IDictionary<string, object?>` | 自动补 `language = "zh"` | `<rapi-doc>` 的属性，按名称覆盖；`null` 移除默认 |
| `Head` | `string?` | | 追加到 `<head>` 末尾的 HTML，按原样输出 |
| `Css` | `string?` | | 追加到 `<style>` 的 CSS，按原样输出 |
| `Lang` | `string` | `zh` | 页面语言（`<html lang>`） |
| `Nonce` | `Func<HttpContext, string?>` | | 读取请求的 CSP nonce，写到所有 `<script>`、`<style>` 上 |
| `Enabled` | `bool` | `true` | `false` 时不映射任何路由 |

非最小 API（Controller）场景与其它签名：

```csharp
// 按路径
app.MapRapiDoc("/docs", options => { ... });

// 关闭（例如只在开发环境启用）
if (app.Environment.IsDevelopment())
{
    app.MapRapiDoc();
}

// 或
app.MapRapiDoc(options => options.Enabled = app.Environment.IsDevelopment());
```

## 7. 内联文档（Spec）

当不想让浏览器再请求一次 OpenAPI 文档（例如文档在内存里生成，或与页面一起发）时，直接把文档写入页面：

```csharp
app.MapRapiDoc(options =>
{
    options.Spec = new
    {
        openapi = "3.1.0",
        info = new { title = "内联文档", version = "1.0" },
        paths = new { },
    };
});
```

`Spec` 可以是 JSON 字符串、`JsonNode` 或任意可序列化的对象。写入页面的 JSON 不会包含可以提前结束 `<script>` 的字符（`<`、`>`、`&`、U+2028、U+2029 会被转义）。

`Spec` 与 `SpecUrl` 同时设置时，页面显示 `Spec`，`SpecUrl` 作为"下载/查看"链接。

## 8. 资源加载：内嵌、CDN、自定义 URL

```csharp
// 默认：脚本包由本应用从内嵌资源提供
options.Assets = RapiDocAssets.Bundled;

// 从 jsDelivr 加载同一版本，带 SRI 校验（不提供本地脚本路由）
options.Assets = RapiDocAssets.Cdn;

// 你自己的地址，可带 SRI
options.Assets = RapiDocAssets.FromUrl("https://cdn.example.com/rapidoc-min.js", "sha384-...");
```

使用 `Cdn` 时不提供 `rapidoc-min.js`、声明文件与语言包路由（例如 `/apidoc/lang/zh.js` 也是 404），页面从 CDN 加载脚本，OAuth 回跳页仍由本应用在自身源上提供。注意：RapiDoc 只在脚本所在目录找 `lang/<code>.js`；rapidoc 16.2.0 的 npm 包 `dist/` 里没有 `lang/` 目录，因此 `Cdn` 模式下中文界面会退回英文，需要中文时请使用默认的 `Bundled`。

## 9. 自定义样式与 head

```csharp
options.Css = "rapi-doc::part(section-navbar){background:#f5f5ff}"; // 按原样写入 <style>
options.Head = "<link rel=\"icon\" href=\"/favicon.ico\">";        // 追加到 </head> 前
```

`Css` 中的 `</style` 会被转义为 `<\/style`，防止提前结束 `<style>` 元素。`Head` 与 `Css` 是开发者自己的标记，按原样输出，不要传入用户输入。

## 10. 安全：CSP nonce 与授权

```csharp
app.MapRapiDoc(options =>
{
    options.Nonce = context => context.Items["csp-nonce"] as string;
});
```

设置了 `Nonce` 时，页面里的每个 `<script>` 与 `<style>`（基础样式、自定义 CSS、脚本标签）都会带上 `nonce="..."`。

保护文档（用中间件或端点约定）：

```csharp
app.MapRapiDoc().RequireAuthorization("AdminOnly");
```

`MapRapiDoc` 的路由全部标记为 `ExcludeFromDescription`，不会出现在它自己展示的 OpenAPI 文档里。

## 11. 反向代理与子路径

- `UsePathBase("/gateway")` 或带转发头的反向代理：页面内写入的脚本、语言包、回跳页、`spec-url` 都会自动带上 `/gateway` 前缀。
- `app.MapGroup("/internal").MapRapiDoc()`：实际路由是 `/internal/apidoc`，页面内 URL 也是 `/internal/apidoc/...`。
- 代理剥离前缀且不给应用任何信息时，用 `PublicUiPath` 告诉页面浏览器的完整路径：

```csharp
app.MapRapiDoc("/", options => options.PublicUiPath = "/public/docs");
```

`PublicUiPath` 会替换掉请求前缀与 `UiPath`，成为页面内所有 URL 的前缀；它只影响页面内容，不影响实际路由。

## 12. OAuth 登录回跳

RapiDoc 的 OAuth 登录弹窗会回到 `{UiPath}/oauth-receiver.html`。本应用会自动在自身源上提供该页面（即使脚本包来自 CDN），无需额外配置。

## 13. 响应头与缓存

- 页面与回跳页：`Cache-Control: no-cache`、`X-Content-Type-Options: nosniff`，`Content-Type: text/html; charset=utf-8`。
- 文件响应（脚本包、声明文件、语言包）：
  - 客户端 `Accept-Encoding` 接受 gzip → 发送 gzip 压缩体 + `Content-Encoding: gzip`；
  - 不接受（HTTP/1.0、curl、旧客户端）→ 回退到解压后的明文，不会返回 406；
  - `ETag` 取 `integration.json` 中的 SRI 哈希，`Cache-Control: no-cache`，`Vary: Accept-Encoding`，`X-Content-Type-Options: nosniff`；
  - 支持 `If-None-Match`（列表、弱校验器 `W/`、`*`）→ 命中返回 `304`。
- 端点同时响应 `GET` 与 `HEAD`，其它方法返回 `405`。

## 14. 内嵌资源与 gzip 机制

```
src/SevenCat.RapiDoc/
├── assets/                     rapidoc 原始发布文件（脚本包、声明文件、integration.json、lang/*.js）
├── assets-packed/              上面文件的 gzip 版本（由脚本生成，内嵌进程序集）
└── SevenCat.RapiDoc.csproj     EmbeddedResource 内嵌 assets-packed/**/*.gz
```

- 资源名规则：`SevenCat.RapiDoc.Assets.<路径，/ 换成 .>.gz`，如 `lang/zh.js` → `SevenCat.RapiDoc.Assets.lang.zh.js.gz`。
- 运行期 `RapiDocBundle` 从程序集读取内嵌 gzip，解压一次后缓存明文与压缩体（进程内）。
- 修改 `assets/` 后执行 `npm run pack-assets` 重新生成 `assets-packed/`；`npm run check-assets` 检查它们是否一致。
- 本包内置 rapidoc **16.2.0**（见 `RAPIDOC_VERSION` 与 `integration.json`）。

### 离线与网络依赖

默认配置下，页面运行期不依赖任何外部网络资源：

- 页面只发出 4 个同源请求：文档页面本身、`rapidoc-min.js`、语言包 `lang/zh.js`、以及 `SpecUrl` 指向的 OpenAPI 文档（默认 `/openapi/v1.json`）；
- 脚本包、声明文件、语言包都在程序集内嵌资源里，不访问 CDN、不加载外部字体或图片（RapiDoc 的图标与样式随脚本包自带）；
- 库代码不包含任何 HTTP 客户端调用，仅依赖 `Microsoft.AspNetCore.App` 共享框架，没有外部 NuGet 依赖。

少数情况下浏览器会发起额外的网络请求，均由页面功能或你的配置决定，而非本库：

| 触发 | 请求地址 |
| :--- | :--- |
| 点击"试用"发送请求 | OpenAPI 文档中 `servers` 定义的地址（即你的 API） |
| OAuth 获取令牌 | OAuth 配置中的 `authUrl` / `tokenUrl` / `refreshUrl` |
| 页面语言不是英文 | 同源的 `lang/<code>.js`（由本应用内嵌提供） |

可选配置 `Assets = RapiDocAssets.Cdn` / `FromUrl(...)` 会让浏览器去 CDN 或你指定的地址加载脚本包——这是显式选择，不是默认行为。若部署环境完全断网，保持默认的 `Bundled` 即可完整使用。

## 15. 示例项目

两个示例展示同一套"图书管理 API"（查询/新增/删除图书），重点演示**浅色主题**与**中文界面**：

| 示例 | 运行 | 打开 | OpenAPI 生成方式 |
| :--- | :--- | :--- | :--- |
| .NET 8 | `dotnet run --project examples/SevenCat.RapiDoc.Example.Net8 --urls http://localhost:4408` | http://localhost:4408/apidoc | Swashbuckle 6.5 + `SwaggerOperationAttribute` / `SwaggerSchemaAttribute` 中文注解 |
| .NET 10 | `dotnet run --project examples/SevenCat.RapiDoc.Example.Net10 --urls http://localhost:4410` | http://localhost:4410/apidoc | 内置 `AddOpenApi()`/`MapOpenApi()` + `WithSummary`/`WithDescription`/`[Description]` |

两个示例共用的页面配置：

```csharp
app.MapRapiDoc(options =>
{
    options.Title = "图书管理 API";
    options.Lang = "zh";
    options.Attributes["color-scheme"] = "light"; // 浅色主题
    options.Attributes["language"] = "zh";        // 中文界面
    options.Attributes["theme"] = "indigo";       // 品牌色
    options.Attributes["render-style"] = "read";
    options.Attributes["schema-style"] = "tree";
    options.Attributes["default-schema-tab"] = "schema";
});
```

> 如果本机未安装 ASP.NET Core 8 运行时，运行 .NET 8 示例前设置 `DOTNET_ROLL_FORWARD=Major`：
> `DOTNET_ROLL_FORWARD=Major dotnet run --project examples/SevenCat.RapiDoc.Example.Net8 --urls http://localhost:4408`

## 16. 开发与测试

```bash
npm run pack-assets                      # 修改 assets/ 后重新生成 gzip 内嵌资源
npm run check-assets                     # 检查 assets-packed/ 与 assets/ 是否同步
dotnet test tests/SevenCat.RapiDoc.Tests -f net10.0
DOTNET_ROLL_FORWARD=Major dotnet test tests/SevenCat.RapiDoc.Tests -f net8.0   # 无 ASP.NET Core 8 运行时
dotnet run --project examples/SevenCat.RapiDoc.Example.Net10 --urls http://localhost:4410
dotnet pack src/SevenCat.RapiDoc -c Release -o artifacts
```

- 测试包含上游 `@rapidoc/embed` 的 27 个一致性 fixture（位于 `tests/SevenCat.RapiDoc.Tests/Fixtures/`）与端点测试。
- 契约实现 `RapiDocContract.cs` 与上游 `packages/rapidoc-embed/src/core.js` 逐函数对应；本包唯一有意差异是默认语言 `zh` 与默认路径 `/apidoc`。

## 17. 常见问题

**页面打开是英文？**
确认 `language` 属性存在：`MapRapiDoc` 会自动补 `language="zh"`；如果是自己配置了 `Attributes` 并把 `language` 设成了别的值，会按你的设置来。检查 `/apidoc/lang/zh.js` 是否返回 200（即使 `UiPath` 改了，语言包也在你配置的路径下）。

**访问 `/apidoc` 404？**
确认已调用 `app.MapRapiDoc()`；如果项目里有 `UseRouting()`、`MapControllers()`，把 `MapRapiDoc()` 放在同一阶段（WebApplication 下直接调用即可）。若改过 `UiPath` 或传了路径参数，访问对应路径。

**.NET 8 没有 `AddOpenApi()`/`MapOpenApi()`？**
用 Swashbuckle（或 NSwag）生成文档并设置 `options.SpecUrl`，见[第 3 节](#3-搭配不同的-openapi-生成器)。

**需要浅色主题但不想每次写 `color-scheme`？**
目前需显式设置 `options.Attributes["color-scheme"] = "light"`（RapiDoc 默认深色）；也可以只用 `"system"` 跟随系统。

**接口文档里的中文说明不显示？**
那是你自己 OpenAPI 文档的内容：Swashbuckle 用 `SwaggerOperationAttribute`/`SwaggerSchemaAttribute`，.NET 10 用 `WithSummary`/`WithDescription`/`[Description]`。翻译只针对 RapiDoc 的界面文本。

**能自定义界面文本吗？**
用 `options.Attributes["labels"]` 覆盖单条文本（键名见 `src/SevenCat.RapiDoc/assets/lang/zh.js` 的键）；完整改一套语言需提供自己的语言包（`language` 指向一个本包未内嵌的代码，并通过 `Assets = FromUrl`/`Cdn` 提供 `lang/<code>.js`）。
