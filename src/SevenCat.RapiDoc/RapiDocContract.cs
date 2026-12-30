// 本文件是 RapiDoc 集成契约（版本 2）的 C# 移植：与 packages/rapidoc-embed/src/core.js 逐函数对应。
// 选项沿用契约中的名字（uiPath、specUrl、scriptUrl），以 JsonObject 传入，因为一致性测试数据按原样读取；
// .NET 风格的命名在 RapiDocOptions / MapRapiDoc 中转换。
// 本文件不依赖任何 ASP.NET Core 类型。
// 选项为 null 或空字符串时视为未设置，从而使用默认值。uiPath 按原样写入页面：传入的是浏览器请求对外可见路径。
// 与上游的唯一差异：默认语言为 zh（上游为 en），因此 RenderHostPage/RenderOAuthReceiverPage 在未给 lang 时
// 输出 zh。DefaultLang 也是 MapRapiDoc 的默认值；契约层要匹配英文 fixture 时可显式传 "en"。

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SevenCat.RapiDoc;

/// <summary>页面、脚本包与 OAuth 回跳页面的地址，以及脚本包的加载方式。</summary>
public sealed record RapiDocUrls(string Page, string Script, string? Integrity, string OAuthReceiver);

/// <summary>集成提供的路由。<c>Kind</c> 取值为 <c>page</c>、<c>oauth-receiver</c> 或 <c>file</c>。</summary>
public sealed record RapiDocRoute(string Path, string Kind, string ContentType, string? File = null);

/// <summary><c>@rapidoc/embed</c> 的集成契约：输入选项，输出路由与 HTML。</summary>
public static class RapiDocContract
{
    /// <summary>
    /// 本移植实现的契约版本：即 fixture 固定的选项、路由与 HTML。它不是本包版本，也不是 <c>@rapidoc/embed</c> 的版本，
    /// 也不是 rapidoc 的 <c>integration.json</c> 中的 <c>contract</c> 字段（那是该文件的格式版本）。
    /// </summary>
    public const int ContractVersion = 2;

    /// <summary>未设置 <c>uiPath</c> 时 API 文档服务的路径。默认 <c>/apidoc</c>；可通过 <see cref="RapiDocOptions.UiPath"/> 覆盖。</summary>
    public const string DefaultUiPath = "/apidoc";

    /// <summary>未指定标题时的页面标题。</summary>
    public const string DefaultTitle = "API Reference";

    /// <summary>未指定语言时的默认语言。<c>zh</c> 对应中文；英文为 <c>en</c>。</summary>
    public const string DefaultLang = "zh";

    /// <summary>脚本包的文件名，位于页面路径之下。</summary>
    public const string ScriptFile = "rapidoc-min.js";

    /// <summary>脚本包第三方声明文件的名字。</summary>
    public const string LicenseFile = "rapidoc-min.js.LICENSE.txt";

    /// <summary>OAuth 回跳页面的文件名。</summary>
    public const string OAuthReceiverFile = "oauth-receiver.html";

    private const string BaseStyle = "html,body{height:100%;margin:0}rapi-doc{height:100vh;width:100%}";
    private const string HtmlType = "text/html; charset=utf-8";

    private static readonly Regex UpperCase = new("[A-Z]", RegexOptions.CultureInvariant);
    private static readonly Regex AttributeNamePattern = new(@"\A[a-z][a-z0-9-]*\z", RegexOptions.CultureInvariant);
    private static readonly Regex StyleEnd = new("</(style)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LanguageCodePattern = new(@"\A[a-z]{2,3}\Z", RegexOptions.CultureInvariant);

    /// <summary>转义 HTML 文本内容与双引号属性值。</summary>
    public static string EscapeHtml(string value) =>
        value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    /// <summary>紧凑 JSON，保持键的输入顺序，且无法提前结束所在 script 元素。</summary>
    /// <param name="spec">文档对象，或其 JSON 文本。</param>
    public static string InlineJson(JsonNode? spec)
    {
        if (spec is JsonValue value && value.GetValueKind() == JsonValueKind.String)
        {
            spec = JsonNode.Parse(value.GetValue<string>());
        }
        return CompactJson(spec)
            .Replace("<", Escape("003c"))
            .Replace(">", Escape("003e"))
            .Replace("&", Escape("0026"))
            .Replace(((char)0x2028).ToString(), Escape("2028"))
            .Replace(((char)0x2029).ToString(), Escape("2029"));
    }

    /// <summary><c>uiPath</c> 选项或其默认值。站点根为 <c>/</c>：空字符串视为未设置。</summary>
    public static string UiPathOf(JsonObject? options) => Given(options?["uiPath"]) ?? DefaultUiPath;

    /// <summary>去掉尾部斜杠的对外 URL 路径；站点根为空字符串。</summary>
    public static string NormalizePath(string? path = DefaultUiPath)
    {
        var trimmed = (path ?? DefaultUiPath).Trim().TrimEnd('/');
        if (trimmed.Length == 0) return "";
        return trimmed.StartsWith('/') ? trimmed : "/" + trimmed;
    }

    /// <summary>
    /// <c>rapi-doc</c> 根据其 <c>language</c> 属性从脚本包所在目录加载的语言包：<c>pt-BR</c> 对应 <c>lang/pt.js</c>。
    /// 英文（文本在脚本包内）或非法语言代码返回 <c>null</c>。
    /// </summary>
    public static string? LanguageFile(JsonObject? options)
    {
        var language = Text((options?["options"] as JsonObject)?["language"]) ?? "";
        var code = language.Trim().ToLowerInvariant().Split('-', '_')[0];
        return LanguageCodePattern.IsMatch(code) && code != "en" ? $"lang/{code}.js" : null;
    }

    /// <summary><c>allowTry</c> 转为 <c>allow-try</c>；已是短横线形式的名称原样通过。</summary>
    public static string AttributeName(string key)
    {
        var name = UpperCase.Replace(key, match => "-" + match.Value.ToLowerInvariant());
        if (!AttributeNamePattern.IsMatch(name))
        {
            throw new ArgumentException($"RapiDoc: \"{key}\" is not a valid attribute name");
        }
        return name;
    }

    /// <summary>页面、脚本包与 OAuth 回跳页面的地址，以及脚本包的加载方式。</summary>
    public static RapiDocUrls EmbedUrls(JsonObject? options)
    {
        var path = NormalizePath(UiPathOf(options));
        var page = path.Length == 0 ? "/" : path;
        var oauthReceiver = $"{path}/{OAuthReceiverFile}";
        var assets = options?["assets"];

        if (assets is JsonObject custom)
        {
            var scriptUrl = Text(custom["scriptUrl"]);
            if (string.IsNullOrEmpty(scriptUrl))
            {
                throw new ArgumentException("RapiDoc: assets.scriptUrl is required");
            }
            var integrity = Text(custom["integrity"]);
            return new RapiDocUrls(page, scriptUrl, string.IsNullOrEmpty(integrity) ? null : integrity, oauthReceiver);
        }

        switch (Given(assets) ?? "bundled")
        {
            case "bundled":
                return new RapiDocUrls(page, $"{path}/{ScriptFile}", null, oauthReceiver);
            case "cdn":
                var manifest = options?["manifest"] as JsonObject;
                var cdn = Text(manifest?["cdn"]);
                var file = (manifest?["files"] as JsonObject)?[ScriptFile] as JsonObject;
                if (string.IsNullOrEmpty(cdn) || file is null)
                {
                    throw new ArgumentException("RapiDoc: assets \"cdn\" needs the integration manifest of rapidoc");
                }
                return new RapiDocUrls(page, cdn + ScriptFile, Text(file["integrity"]), oauthReceiver);
            default:
                throw new ArgumentException("RapiDoc: assets must be \"bundled\", \"cdn\" or { scriptUrl }");
        }
    }

    /// <summary>
    /// <c>rapi-doc</c> 的属性名与值对，按名称排序。<c>spec-url</c> 与 <c>oauth-receiver</c> 来自集成选项，
    /// <c>options.options</c> 可追加并覆盖它们。值为 null 时省略该属性。
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> ToAttributes(JsonObject? options)
    {
        var attributes = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        var specUrl = options?["specUrl"];
        if (!string.IsNullOrEmpty(Text(specUrl))) attributes["spec-url"] = specUrl;
        attributes["oauth-receiver"] = JsonValue.Create(EmbedUrls(options).OAuthReceiver);
        if (options?["options"] is JsonObject extra)
        {
            foreach (var (key, value) in extra) attributes[AttributeName(key)] = value;
        }
        return attributes
            .Where(pair => pair.Value is not null)
            .Select(pair => new KeyValuePair<string, string>(pair.Key, AttributeValue(pair.Value!)))
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 承载 <c>rapi-doc</c> 的 HTML 页面。<c>head</c> 与 <c>css</c> 按原样写入：它们是开发者自己的标记，不是用户输入。
    /// 未给 <c>lang</c> 时使用 <see cref="DefaultLang"/>。
    /// </summary>
    public static string RenderHostPage(JsonObject? options)
    {
        var urls = EmbedUrls(options);
        var nonce = Text(options?["nonce"]);
        var nonceAttribute = string.IsNullOrEmpty(nonce) ? "" : $" nonce=\"{EscapeHtml(nonce)}\"";
        var lines = new List<string>
        {
            "<!doctype html>",
            $"<html lang=\"{EscapeHtml(Given(options?["lang"]) ?? DefaultLang)}\">",
            "  <head>",
            "    <meta charset=\"utf-8\">",
            "    <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">",
            $"    <title>{EscapeHtml(Given(options?["title"]) ?? DefaultTitle)}</title>",
            $"    <style{nonceAttribute}>{BaseStyle}</style>",
        };
        var css = Text(options?["css"]);
        if (!string.IsNullOrEmpty(css))
        {
            lines.Add($"    <style{nonceAttribute}>{StyleEnd.Replace(css, @"<\/$1")}</style>");
        }
        lines.Add($"    {ScriptTag(urls, nonce)}");
        var head = Text(options?["head"]);
        if (!string.IsNullOrEmpty(head)) lines.Add($"    {head}");
        lines.Add("  </head>");
        lines.Add("  <body>");

        var attributes = ToAttributes(options);
        var spec = options?["spec"];
        var hasSpec = spec is not null && Text(spec) != "";
        if (attributes.Count == 0)
        {
            lines.Add(hasSpec ? "    <rapi-doc>" : "    <rapi-doc></rapi-doc>");
        }
        else
        {
            lines.Add("    <rapi-doc");
            foreach (var (name, value) in attributes) lines.Add($"      {name}=\"{EscapeHtml(value)}\"");
            lines.Add(hasSpec ? "    >" : "    ></rapi-doc>");
        }
        if (hasSpec)
        {
            lines.Add($"      <script type=\"application/json\" slot=\"rapidoc-spec\">{InlineJson(spec)}</script>");
            lines.Add("    </rapi-doc>");
        }
        lines.Add("  </body>");
        lines.Add("</html>");
        lines.Add("");
        return string.Join("\n", lines);
    }

    /// <summary>
    /// OAuth 提供方把登录弹窗送回时打开的页面。它必须与宿主页面同源，即使脚本包来自 CDN 也是如此。
    /// 未给 <c>lang</c> 时使用 <see cref="DefaultLang"/>。
    /// </summary>
    public static string RenderOAuthReceiverPage(JsonObject? options) =>
        string.Join(
            "\n",
            "<!doctype html>",
            $"<html lang=\"{EscapeHtml(Given(options?["lang"]) ?? DefaultLang)}\">",
            "  <head>",
            "    <meta charset=\"utf-8\">",
            "    <title>OAuth sign-in</title>",
            $"    {ScriptTag(EmbedUrls(options), Text(options?["nonce"]))}",
            "  </head>",
            "  <body>",
            "    <oauth-receiver></oauth-receiver>",
            "  </body>",
            "</html>",
            "");

    /// <summary>
    /// 集成提供的路由。<c>page</c> 与 <c>oauth-receiver</c> 由页面渲染；<c>file</c> 是 rapidoc 的 dist 目录中的文件，
    /// 仅在 <c>assets</c> 为 <c>bundled</c> 时提供。当页面语言不是英文时，语言包是额外的文件。
    /// </summary>
    public static IReadOnlyList<RapiDocRoute> EmbedRoutes(JsonObject? options)
    {
        var path = NormalizePath(UiPathOf(options));
        var urls = EmbedUrls(options);
        var routes = new List<RapiDocRoute>
        {
            new(urls.Page, "page", HtmlType),
            new(urls.OAuthReceiver, "oauth-receiver", HtmlType),
        };
        if (options?["assets"] is not JsonObject && (Given(options?["assets"]) ?? "bundled") == "bundled")
        {
            routes.Add(new(urls.Script, "file", "text/javascript; charset=utf-8", ScriptFile));
            routes.Add(new($"{path}/{LicenseFile}", "file", "text/plain; charset=utf-8", LicenseFile));
            var language = LanguageFile(options);
            if (language is not null)
            {
                routes.Add(new($"{path}/{language}", "file", "text/javascript; charset=utf-8", language));
            }
        }
        return routes;
    }

    /// <summary>为某个 UTF-16 码元生成 JSON 转义，避免本文件本身出现该转义序列。</summary>
    private static string Escape(string hex) => "\\" + "u" + hex;

    private static string ScriptTag(RapiDocUrls urls, string? nonce)
    {
        var tag = $"<script type=\"module\" src=\"{EscapeHtml(urls.Script)}\"";
        if (!string.IsNullOrEmpty(urls.Integrity))
        {
            tag += $" integrity=\"{EscapeHtml(urls.Integrity)}\" crossorigin=\"anonymous\"";
        }
        if (!string.IsNullOrEmpty(nonce)) tag += $" nonce=\"{EscapeHtml(nonce)}\"";
        return tag + "></script>";
    }

    /// <summary>按 JavaScript 的 String() 写法输出值；缺失值、对象或数组返回 null。</summary>
    private static string? Text(JsonNode? node)
    {
        if (node is not JsonValue value) return null;
        return value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => NumberText(value),
            _ => value.ToJsonString(),
        };
    }

    /// <summary>选项的文本值。缺失、null 与空字符串都表示该选项未设置。</summary>
    private static string? Given(JsonNode? node)
    {
        var text = Text(node);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string AttributeValue(JsonNode value) => Text(value) ?? CompactJson(value);

    /// <summary>带小数的整数（2.0）去掉小数部分，与 JavaScript 的写法一致。</summary>
    private static string NumberText(JsonValue value)
    {
        var raw = value.ToJsonString();
        if (
            raw.AsSpan().IndexOfAny('.', 'e', 'E') >= 0
            && decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && number == decimal.Truncate(number)
            && Math.Abs(number) < 1_000_000_000_000_000m
        )
        {
            return decimal.Truncate(number).ToString("0", CultureInfo.InvariantCulture);
        }
        return raw;
    }

    /// <summary>
    /// 不带空白的 JSON，写法与 JavaScript 的 JSON.stringify 一致：键保持输入顺序，非 ASCII 字符原样输出。
    /// （System.Text.Json 自带的写入器会转义更多字符。）
    /// </summary>
    private static string CompactJson(JsonNode? node)
    {
        var json = new StringBuilder();
        WriteJson(json, node);
        return json.ToString();
    }

    private static void WriteJson(StringBuilder json, JsonNode? node)
    {
        switch (node)
        {
            case null:
                json.Append("null");
                break;
            case JsonObject members:
                json.Append('{');
                var firstMember = true;
                foreach (var (key, value) in members)
                {
                    if (!firstMember) json.Append(',');
                    firstMember = false;
                    WriteString(json, key);
                    json.Append(':');
                    WriteJson(json, value);
                }
                json.Append('}');
                break;
            case JsonArray items:
                json.Append('[');
                for (var index = 0; index < items.Count; index++)
                {
                    if (index > 0) json.Append(',');
                    WriteJson(json, items[index]);
                }
                json.Append(']');
                break;
            default:
                var scalar = (JsonValue)node;
                switch (scalar.GetValueKind())
                {
                    case JsonValueKind.String:
                        WriteString(json, scalar.GetValue<string>());
                        break;
                    case JsonValueKind.Number:
                        json.Append(NumberText(scalar));
                        break;
                    default:
                        json.Append(scalar.ToJsonString());
                        break;
                }
                break;
        }
    }

    private static void WriteString(StringBuilder json, string text)
    {
        json.Append('"');
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            switch (character)
            {
                case '"':
                    json.Append("\\\"");
                    break;
                case '\\':
                    json.Append("\\\\");
                    break;
                case '\b':
                    json.Append("\\b");
                    break;
                case '\f':
                    json.Append("\\f");
                    break;
                case '\n':
                    json.Append("\\n");
                    break;
                case '\r':
                    json.Append("\\r");
                    break;
                case '\t':
                    json.Append("\\t");
                    break;
                default:
                    var pairedSurrogate =
                        (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
                        || (char.IsLowSurrogate(character) && index > 0 && char.IsHighSurrogate(text[index - 1]));
                    if (character < ' ' || (char.IsSurrogate(character) && !pairedSurrogate))
                    {
                        json.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        json.Append(character);
                    }
                    break;
            }
        }
        json.Append('"');
    }
}
