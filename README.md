# SevenCat.RapiDoc

[![NuGet](https://img.shields.io/nuget/v/sevencat.rapidoc.svg)](https://www.nuget.org/packages/sevencat.rapidoc) [![NuGet Downloads](https://img.shields.io/nuget/dt/sevencat.rapidoc.svg)](https://www.nuget.org/packages/sevencat.rapidoc)

在 ASP.NET Core 应用中提供 [RapiDoc](https://rapidocui.com) API 文档页面，面向 OpenAPI 文档，并带可发起请求的控制台。

本项目仿照 `RapiDoc.AspNetCore`（`rapidoc-dotnet` 集成）实现，支持 **.NET 8 及以上**（编译目标为 `net8.0`）。rapidoc 的脚本包、声明文件、`integration.json` 与语言包都以 **gzip 压缩形式内嵌在程序集**中，部署时不需要附带静态文件夹；页面打开时只请求本应用的文档地址，**不会向任何外部站点请求脚本、样式、字体或图片**。界面文本默认中文（`zh`）。

![浅色主题中文界面](docs/images/overview.png)

| 接口详情（中文参数与架构） | 试用（请求 / 响应） |
| :---: | :---: |
| ![接口详情](docs/images/operation.png) | ![试用响应](docs/images/try.png) |

```bash
dotnet add package sevencat.rapidoc
```

NuGet 包：[sevencat.rapidoc](https://www.nuget.org/packages/sevencat.rapidoc)。完整的使用文档见 [`docs/usage.md`](docs/usage.md)。

```csharp
using SevenCat.RapiDoc;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();

var app = builder.Build();

app.MapOpenApi(); // OpenAPI 文档，位于 /openapi/v1.json
app.MapRapiDoc(); // API 文档，位于 /apidoc

app.Run();
```

访问 `/apidoc`。页面会读取 `MapOpenApi()` 提供的文档；脚本包来自本程序集内嵌资源，不会从其他站点加载。若使用 Swashbuckle 或 NSwag，可设置 `options.SpecUrl = "/swagger/v1/swagger.json"`。

## 选项

```csharp
app.MapRapiDoc("/reference", options =>
{
    options.Title = "Pets API";
    options.Attributes["render-style"] = "focused";
    options.Attributes["allow-try"] = false;
    // options.Attributes["language"] = "en"; // 界面语言默认 zh（中文）
});
```

与 `RapiDoc.AspNetCore` 保持相同的选项集合：`UiPath`、`SpecUrl`、`Spec`、`Title`、`Assets`（`Bundled`/`Cdn`/`FromUrl`）、`Attributes`、`Head`、`Css`、`Lang`（默认 `zh`，即 `<html lang>`）、`Nonce`、`PublicUiPath`、`Enabled`。详见 `src/SevenCat.RapiDoc/README.md`。

路由前缀默认是 **`/apidoc`**（上游为 `/docs`），可在上层覆盖：

```csharp
app.MapRapiDoc();                 // /apidoc（默认）
app.MapRapiDoc("/docs");          // 改成 /docs
app.MapRapiDoc(options => options.UiPath = "/docs"); // 同上，通过选项配置
app.MapGroup("/internal").MapRapiDoc(); // 路由组前缀叠加：/internal/apidoc
```

优先级：`options.UiPath`（选项）> `MapRapiDoc` 第一个参数 > 默认 `/apidoc`；`""` 视为未设置，回到默认值。

## 内嵌与 gzip

- `src/SevenCat.RapiDoc/assets/` 存放 rapidoc 的原始发布文件（`rapidoc-min.js`、`rapidoc-min.js.LICENSE.txt`、`integration.json` 以及 `lang/*.js` 语言包）。
- `npm run pack-assets`（`scripts/pack-assets.mjs`）把它们压缩成 gzip 输出到 `src/SevenCat.RapiDoc/assets-packed/`；csproj 用 `EmbeddedResource` 内嵌 `assets-packed/**/*.gz`。
- 运行时 `RapiDocBundle` 读取内嵌资源：客户端 `Accept-Encoding` 接受 gzip 时直接返回压缩体（`Content-Encoding: gzip`），否则回退到解压后的明文；所有文件响应带 `ETag`（`integration.json` 中的 SRI 哈希）、`Vary: Accept-Encoding`，并支持 `If-None-Match` / `304`。

## 中文支持

- 默认页面 `<html lang="zh">`，并在 `<rapi-doc>` 上自动补上 `language="zh"`（只有设置了 `language` 属性，RapiDoc 才会加载语言包；默认语言为中文，故由 `MapRapiDoc` 补上）。
- `/apidoc/lang/zh.js`（默认路径下）提供内嵌的中文语言包。`en` 的文本在脚本包内，`de`、`es`、`fr`、`ja`、`pt`、`ru`、`ar` 语言包也已内嵌；未内嵌的语言包不生成路由（RapiDoc 会显示英文且不会请求它）。
- 切换界面语言：`options.Attributes["language"] = "en"`。页面语言（`<html lang>`）则用 `options.Lang`。

## 示例

两个示例演示相同的内容：一个"图书管理 API"（查询、新增、删除图书），**浅色主题**（`color-scheme="light"`）与**中文界面**（默认 `language="zh"`、中文标题与接口说明）。

| 示例 | 运行 | 打开 | 说明 |
| :--- | :--- | :--- | :--- |
| .NET 8 | `dotnet run --project examples/SevenCat.RapiDoc.Example.Net8 --urls http://localhost:4408` | http://localhost:4408/apidoc | 用 Swashbuckle 生成 OpenAPI 文档，`WithMetadata(new SwaggerOperationAttribute(...))` 写中文说明 |
| .NET 10 | `dotnet run --project examples/SevenCat.RapiDoc.Example.Net10 --urls http://localhost:4410` | http://localhost:4410/apidoc | 用内置 `AddOpenApi()` / `MapOpenApi()`，`WithSummary` / `WithDescription` / `[Description]` 写中文说明 |

浅色主题与中文界面的关键配置（两个示例相同）：

```csharp
app.MapRapiDoc(options =>
{
    options.Title = "图书管理 API";
    options.Lang = "zh";
    options.Attributes["color-scheme"] = "light"; // 浅色主题（默认 dark）
    options.Attributes["language"] = "zh";        // 中文界面
    options.Attributes["theme"] = "indigo";       // 品牌色
});
```

> 若本机未安装 ASP.NET Core 8 运行时，运行 .NET 8 示例前设置 `DOTNET_ROLL_FORWARD=Major`（如 `DOTNET_ROLL_FORWARD=Major dotnet run --project examples/SevenCat.RapiDoc.Example.Net8 ...`）。

## 开发

```bash
npm run pack-assets                 # 修改 assets/ 后重新生成 gzip 内嵌资源
npm run check-assets                # 检查 assets-packed 是否与 assets 同步
dotnet test tests/SevenCat.RapiDoc.Tests -f net10.0
dotnet run --project examples/SevenCat.RapiDoc.Example.Net10 --urls http://localhost:4410
dotnet pack src/SevenCat.RapiDoc -c Release -o artifacts
```

本项目内置 rapidoc 16.2.0（版本见 `RAPIDOC_VERSION` 与 `integration.json`）。MIT 许可。

### 参考

- 原项目：`RapiDoc.AspNetCore`（`rapidoc-dotnet` 集成），契约移植自 `@rapidoc/embed` 的 `core.js`，一致性测试数据来自上游 `conformance/fixtures`。
- 测试项目对 `net8.0` 与 `net10.0` 双目标构建；若机器未安装 ASP.NET Core 8 运行时，可用 `DOTNET_ROLL_FORWARD=Major dotnet test ... -f net8.0` 向上滚动运行。
