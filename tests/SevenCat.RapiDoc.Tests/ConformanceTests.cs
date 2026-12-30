// 用 @rapidoc/embed 的一致性测试数据检验契约的 C# 移植版本。
// 与上游的唯一差异：默认语言为 zh（上游为 en），因此在默认场景下给契约补上 lang="zh"，
// 其余输出（含显式 lang 的 fixture）必须逐字节一致。

using System.Text;
using System.Text.Json.Nodes;

namespace SevenCat.RapiDoc.Tests;

public class ConformanceTests
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");

    public static TheoryData<string> Cases()
    {
        var cases = new TheoryData<string>();
        if (!Directory.Exists(Fixtures)) return cases;
        foreach (var folder in Directory.GetDirectories(Fixtures).Order(StringComparer.Ordinal))
        {
            if (File.Exists(Path.Combine(folder, "input.json"))) cases.Add(Path.GetFileName(folder));
        }
        return cases;
    }

    [Fact]
    public void FindsTheFixtures() => Assert.True(Cases().Count >= 27, $"no conformance fixtures in {Fixtures}");

    /// <summary>
    /// 测试数据中的选项按上游默认（英文、路径 /docs）书写；本包默认中文、默认路径 /apidoc。
    /// 这里把默认语言对齐到 zh、默认路径对齐到上游的 /docs，再与 fixture 的期望输出比较；
    /// 本包默认值 /apidoc 另有测试覆盖（DefaultsToChinese 与端点测试）。
    /// </summary>
    private static JsonObject WithDefaultLanguage(JsonObject? options)
    {
        // 缺少 options 时也返回一个空对象补上 lang（上游的 oauth-receiver fixture 没有 options）
        var copy = new JsonObject();
        if (options is not null)
        {
            foreach (var (key, value) in options) copy[key] = value?.DeepClone();
        }
        // 契约中空字符串、null 与缺失都视为未设置，本包缺省为 zh
        if (!copy.TryGetPropertyValue("lang", out var lang) || lang is null || lang is JsonValue langValue && langValue.GetValueKind() == System.Text.Json.JsonValueKind.String && langValue.GetValue<string>() == "")
        {
            copy["lang"] = RapiDocContract.DefaultLang;
        }
        if (!copy.TryGetPropertyValue("uiPath", out var uiPath) || uiPath is null || uiPath is JsonValue uiPathValue && uiPathValue.GetValueKind() == System.Text.Json.JsonValueKind.String && uiPathValue.GetValue<string>() == "")
        {
            // 上游 fixture 的期望以 /docs 为默认路径
            copy["uiPath"] = "/docs";
        }
        return copy;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Fixture(string name)
    {
        var folder = Path.Combine(Fixtures, name);
        var input = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "input.json"), Encoding.UTF8))!.AsObject();
        var options = input["options"] as JsonObject;
        var page = input["page"]!.GetValue<string>();

        if (page == "routes")
        {
            var expected = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "expected.json"), Encoding.UTF8));
            var actual = new JsonArray();
            foreach (var route in RapiDocContract.EmbedRoutes(WithDefaultLanguage(options)))
            {
                var item = new JsonObject { ["path"] = route.Path, ["kind"] = route.Kind };
                if (route.File is not null) item["file"] = route.File;
                item["contentType"] = route.ContentType;
                actual.Add(item);
            }
            Assert.True(JsonNode.DeepEquals(expected, actual), $"routes differ: {actual.ToJsonString()}");
            return;
        }

        var contractOptions = WithDefaultLanguage(options);
        var html = page == "host"
            ? RapiDocContract.RenderHostPage(contractOptions)
            : RapiDocContract.RenderOAuthReceiverPage(contractOptions);
        // 上游 fixture 以英文为默认语言；本包默认中文（WithDefaultLanguage 补上 lang=zh）。
        // 未显式设置 lang（缺失、null 或空字符串）的 fixture，其期望页面里的默认英文需对齐到 zh
        var lang = options?["lang"];
        var languageGiven = lang is JsonValue langValue
            && langValue.GetValueKind() == System.Text.Json.JsonValueKind.String
            && !string.IsNullOrEmpty(langValue.GetValue<string>());
        var expectedText = NormalizeNewlines(File.ReadAllText(Path.Combine(folder, "expected.html"), Encoding.UTF8));
        if (!languageGiven)
        {
            expectedText = expectedText.Replace("lang=\"en\">", $"lang=\"{RapiDocContract.DefaultLang}\">");
        }
        AssertSamePage(expectedText, html);
    }

    /// <summary>契约始终以 <c>\n</c> 连接各行；Windows 上检出的 fixture 可能带 CRLF，比较前统一换行符。</summary>
    private static string NormalizeNewlines(string text) => text.Replace("\r\n", "\n");

    private const string SpecOpen = "<script type=\"application/json\" slot=\"rapidoc-spec\">";
    private const string SpecClose = "</script>";

    /// <summary>去掉内联 spec 后的页面，以及内联 spec 的文本（没有时为 null）。</summary>
    private static (string Page, string? Spec) SplitPage(string html)
    {
        var start = html.IndexOf(SpecOpen, StringComparison.Ordinal);
        if (start < 0) return (html, null);
        var begin = start + SpecOpen.Length;
        var end = html.IndexOf(SpecClose, begin, StringComparison.Ordinal);
        return (html[..begin] + html[end..], html[begin..end]);
    }

    /// <summary>与契约相同的比较方式：逐字节比较，内联 spec 按解析后的 JSON 比较。</summary>
    private static void AssertSamePage(string expected, string actual)
    {
        var (expectedPage, expectedSpec) = SplitPage(expected);
        var (actualPage, actualSpec) = SplitPage(actual);
        Assert.Equal(expectedPage, actualPage);
        if (expectedSpec is null) return;
        Assert.NotNull(actualSpec);
        Assert.True(actualSpec.IndexOfAny(['<', '>', '&', (char)0x2028, (char)0x2029, '\n']) < 0, "the inline spec cannot end its script element");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expectedSpec), JsonNode.Parse(actualSpec)), $"inline spec differs: {actualSpec}");
    }

    [Fact]
    public void DefaultsToChinese()
    {
        var html = RapiDocContract.RenderHostPage(null);
        Assert.Contains("<html lang=\"zh\">", html);
        Assert.Contains("<html lang=\"zh\">", RapiDocContract.RenderOAuthReceiverPage(null));
        // 默认路径为 /apidoc（上游为 /docs）
        Assert.Contains("src=\"/apidoc/rapidoc-min.js\"", html);
        Assert.Contains("oauth-receiver=\"/apidoc/oauth-receiver.html\"", html);
        // 显式指定英文时与上游英文默认一致
        var english = RapiDocContract.RenderHostPage(new JsonObject { ["lang"] = "en" });
        Assert.Contains("<html lang=\"en\">", english);
    }

    [Fact]
    public void ComparesAPageByteForByteExceptTheInlineSpec()
    {
        static string Page(string spec, string title = "T") =>
            $"<title>{title}</title>\n      {SpecOpen}{spec}{SpecClose}\n    </rapi-doc>\n";

        AssertSamePage(Page("{\"a\":2,\"b\":1}"), Page("{\"b\":1,\"a\":2}"));
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AssertSamePage(Page("{\"a\":2,\"b\":1}"), Page("{\"a\":3,\"b\":1}")));
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AssertSamePage(Page("{}"), Page("{}", "T ")));
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AssertSamePage(Page("{\"a\":\"x\"}"), Page("{\"a\":\"<\"}")));
    }

    [Fact]
    public void InlineJsonCannotEndItsScriptElement()
    {
        var lineSeparator = ((char)0x2028).ToString();
        var paragraphSeparator = ((char)0x2029).ToString();
        var name = "Zo" + (char)0xEB + " " + char.ConvertFromUtf32(0x1F600);
        var spec = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "</script><b>&",
                ["note"] = "a" + lineSeparator + "b" + paragraphSeparator + "\ttab \"quoted\" back\\slash",
                ["name"] = name,
            },
        };
        var text = RapiDocContract.InlineJson(spec);
        Assert.DoesNotContain("<", text);
        Assert.DoesNotContain(">", text);
        Assert.DoesNotContain("&", text);
        Assert.DoesNotContain(lineSeparator, text);
        Assert.DoesNotContain(paragraphSeparator, text);
        Assert.Contains(name, text); // 其他非 ASCII 字符原样输出
        Assert.True(JsonNode.DeepEquals(spec, JsonNode.Parse(text)));
        Assert.Equal(text, RapiDocContract.InlineJson(JsonValue.Create(spec.ToJsonString())));
    }

    [Fact]
    public void WritesValuesAsJavaScriptDoes()
    {
        var options = new JsonObject
        {
            ["options"] = JsonNode.Parse("""{"a":2.0,"b":1.5,"c":true,"d":[1,"x",null],"e":10,"oauth-receiver":null}"""),
        };
        var attributes = RapiDocContract.ToAttributes(options);
        Assert.Equal(
            ["a=2", "b=1.5", "c=true", "d=[1,\"x\",null]", "e=10"],
            attributes.Select(pair => $"{pair.Key}={pair.Value}"));
        Assert.Throws<ArgumentException>(() => RapiDocContract.AttributeName("on click"));
        Assert.Throws<ArgumentException>(() => RapiDocContract.AttributeName("x\n"));
    }

    [Fact]
    public void ReadsUiPathAndNoOtherNameForIt()
    {
        // 本包默认路径为 /apidoc（上游为 /docs）
        Assert.Equal("/apidoc", RapiDocContract.EmbedUrls(new JsonObject { ["path"] = "/old/" }).Page);
        Assert.Equal("/new", RapiDocContract.EmbedUrls(new JsonObject { ["path"] = "/old", ["uiPath"] = "new" }).Page);
        Assert.Equal("/apidoc", RapiDocContract.EmbedUrls(null).Page);
        Assert.Equal("/apidoc", RapiDocContract.EmbedUrls(new JsonObject { ["uiPath"] = "" }).Page);
        Assert.Equal("/", RapiDocContract.EmbedUrls(new JsonObject { ["uiPath"] = "/" }).Page);
        Assert.Equal(2, RapiDocContract.ContractVersion);
    }

    [Fact]
    public void TakesAnEmptyOptionAsAnAbsentOne()
    {
        var empty = JsonNode.Parse("""{"uiPath":"","specUrl":"","spec":"","title":"","assets":"","head":"","css":"","lang":"","nonce":""}""")!.AsObject();
        Assert.Equal(RapiDocContract.RenderHostPage(null), RapiDocContract.RenderHostPage(empty));
        Assert.Equal(4, RapiDocContract.EmbedRoutes(empty).Count);
        var custom = JsonNode.Parse("""{"assets":{"scriptUrl":"/x.js"}}""")!.AsObject();
        Assert.Equal(2, RapiDocContract.EmbedRoutes(custom).Count);
    }

    [Fact]
    public void LanguageFileFollowsTheBundle()
    {
        Assert.Null(RapiDocContract.LanguageFile(null));
        Assert.Null(RapiDocContract.LanguageFile(JsonNode.Parse("""{"options":{"language":"en-GB"}}""") as JsonObject));
        Assert.Equal("lang/zh.js", RapiDocContract.LanguageFile(JsonNode.Parse("""{"options":{"language":"zh-CN"}}""") as JsonObject));
        Assert.Equal("lang/pt.js", RapiDocContract.LanguageFile(JsonNode.Parse("""{"options":{"language":"PT_br"}}""") as JsonObject));
        Assert.Null(RapiDocContract.LanguageFile(JsonNode.Parse("""{"options":{"language":"../de"}}""") as JsonObject));
        Assert.Null(RapiDocContract.LanguageFile(JsonNode.Parse("""{"options":{"language":"english"}}""") as JsonObject));
    }
}
