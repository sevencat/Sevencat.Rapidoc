# AGENTS.md — `SevenCat.RapiDoc`

## 项目范围与身份

- 包：`SevenCat.RapiDoc`，命名空间 `SevenCat.RapiDoc`。目标框架 `net8.0`（可运行在更新的 ASP.NET Core 上），仅依赖共享框架。
- 仿照 `RapiDoc.AspNetCore`（`rapidoc-dotnet` 集成）实现：`app.MapRapiDoc()` 提供 API 文档页面、OAuth 回跳页面与 rapidoc 文件。
- `RapiDocContract.cs` 是 `@rapidoc/embed` 契约（版本 2）的 C# 移植，与上游 `packages/rapidoc-embed/src/core.js` 逐函数对应。唯一有意差异：默认语言为 `zh`（上游为 `en`）。
- rapidoc 发布文件放在 `src/SevenCat.RapiDoc/assets/`，由 `npm run pack-assets` 压缩到 `src/SevenCat.RapiDoc/assets-packed/` 并内嵌进程序集（gzip）。

| 文件 | 作用 |
| :--- | :--- |
| `src/SevenCat.RapiDoc/RapiDocContract.cs` | 契约：选项 → 路由与 HTML，无 ASP.NET Core 类型依赖 |
| `src/SevenCat.RapiDoc/RapiDocOptions.cs` | `RapiDocOptions`、`RapiDocAssets` 与内部 `RapiDocAsset` |
| `src/SevenCat.RapiDoc/RapiDocEndpointRouteBuilderExtensions.cs` | `MapRapiDoc`、`RapiDocBundle`（从内嵌 gzip 读取资源） |
| `src/SevenCat.RapiDoc/assets/` | rapidoc 发布：`rapidoc-min.js`、声明文件、`integration.json`、`lang/*.js` |
| `src/SevenCat.RapiDoc/assets-packed/` | 上述文件的 gzip 版本（由脚本生成，参与内嵌） |
| `scripts/pack-assets.mjs` | 把 `assets/` 打包为 `assets-packed/`；`--check` 只校验 |
| `tests/SevenCat.RapiDoc.Tests/` | 一致性测试（上游 fixtures，位于 `Fixtures/`）与端点测试 |
| `examples/SevenCat.RapiDoc.Example.Net8/` | .NET 8 示例（Swashbuckle 生成文档；浅色主题 + 中文）：`dotnet run --urls http://localhost:4408` |
| `examples/SevenCat.RapiDoc.Example.Net10/` | .NET 10 示例（内置 OpenAPI；浅色主题 + 中文）：`dotnet run --urls http://localhost:4410` |

## 不变量

- 选项命名与上游一致（`UiPath`、`SpecUrl`、`Assets` 等），空字符串视为未设置。
- 一致性测试与上游 fixture 对比：页面逐字节一致（内联 spec 按 JSON 比较）；默认语言差异通过给 fixture 补 `lang="zh"` 对齐。
- 默认语言 `RapiDocContract.DefaultLang = "zh"`：契约渲染时缺省输出 `zh`；`MapRapiDoc` 在 `Attributes` 没有 `language` 时自动补 `attributes["language"] = "zh"`，否则 RapiDoc 前端不会加载中文语言包。
- 语言包路由：`{uiPath}/lang/<code>.js`，`<code>` 取 `language` 属性的小写、首个 `-`/`_` 之前的部分；`en` 或非 2~3 个字母的代码不产生路由。只有内嵌存在的语言包才生成路由。
- 内嵌资源名：`SevenCat.RapiDoc.Assets.<路径，/ 换成 .>.gz`（如 `SevenCat.RapiDoc.Assets.lang.zh.js.gz`）。
- 文件响应：客户端接受 gzip 发送压缩体，否则回退明文；`ETag` 取 `integration.json` 中的 SRI 哈希；`Vary: Accept-Encoding`、`X-Content-Type-Options: nosniff`、`Cache-Control: no-cache`；支持 `If-None-Match` / 304。
- 源文件不使用 `\u` 转义（上游约定，避免编辑工具误解）；`RapiDocContract` 中通过 `Escape("003c")` 构造。
- 警告视为错误；公开成员需 XML 文档注释。

## 常用命令（在本目录）

| 命令 | 用途 |
| :--- | :--- |
| `npm run pack-assets` | 修改 `assets/` 后重新生成 `assets-packed/` |
| `npm run check-assets` | 校验 `assets-packed/` 与 `assets/` 一致 |
| `dotnet test tests/SevenCat.RapiDoc.Tests -f net10.0` | 运行测试（net8.0 需 ASP.NET Core 8 运行时，或用 `DOTNET_ROLL_FORWARD=Major`） |
| `dotnet run --project examples/SevenCat.RapiDoc.Example.Net8 --urls http://localhost:4408` | 运行 .NET 8 示例（浅色主题 + 中文） |
| `dotnet run --project examples/SevenCat.RapiDoc.Example.Net10 --urls http://localhost:4410` | 运行 .NET 10 示例（浅色主题 + 中文） |
| `dotnet pack src/SevenCat.RapiDoc -c Release -o artifacts` | 打包 NuGet 包 |
