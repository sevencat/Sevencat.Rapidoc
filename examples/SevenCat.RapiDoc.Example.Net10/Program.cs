// .NET 10 示例：
//   dotnet run --project examples/SevenCat.RapiDoc.Example.Net10 --urls http://localhost:4410
//   打开 http://localhost:4410/apidoc —— 浅色主题（color-scheme="light"）、中文界面
//
// 使用 .NET 10 内置的 AddOpenApi() / MapOpenApi()，接口说明用 WithTags / WithSummary /
// WithDescription 等注解写中文。

using System.ComponentModel;
using Microsoft.AspNetCore.Builder;
using SevenCat.RapiDoc;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi(options =>
{
    // 文档信息（标题、描述）写中文；不设置时默认是 "<应用名> | v1"
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "图书管理 API";
        document.Info.Version = "v1";
        document.Info.Description = "演示 SevenCat.RapiDoc 的中文文档与浅色主题：查询、新增、删除图书。";
        return Task.CompletedTask;
    });
});

var app = builder.Build();

app.MapOpenApi(); // OpenAPI 文档：/openapi/v1.json

// 浅色主题 + 中文界面：
//   color-scheme="light"  —— RapiDoc 自身的浅色调（默认是深色 dark）
//   language="zh"         —— 中文界面文本（本包默认就会补上 language="zh"，这里写出来便于理解）
//   页面 <html lang> 默认也是 zh（由 options.Lang 控制）
app.MapRapiDoc(options =>
{
    options.Title = "图书管理 API";
    options.Lang = "zh";
    options.Attributes["color-scheme"] = "light";      // 浅色主题
    options.Attributes["language"] = "zh";            // 中文界面
    options.Attributes["theme"] = "indigo";           // 品牌色（每个预设都有浅色与深色调色板）
    options.Attributes["render-style"] = "read";      // 自上而下的阅读式页面
    options.Attributes["schema-style"] = "tree";      // 模型用树形展示
    options.Attributes["default-schema-tab"] = "schema";
    options.Attributes["fill-request-fields-with-example"] = true;
});

// 领域模型
var books = new Dictionary<int, Book>
{
    [1] = new(1, "深入理解计算机系统", "龚奕利", "9787111544937", 139.00m, new DateOnly(2016, 11, 1)),
    [2] = new(2, "算法导论", "殷建平", "9787111407010", 128.00m, new DateOnly(2013, 1, 1)),
};

// GET /api/books —— 图书列表
app.MapGet("/api/books", (
    [Description("书名或作者关键字（模糊匹配，可为空）")] string? keyword,
    [Description("页码，从 1 开始")] int? page,
    [Description("每页条数，1~50")] int? pageSize) =>
{
    var query = books.Values.AsEnumerable();
    if (!string.IsNullOrEmpty(keyword))
    {
        query = query.Where(b => b.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || b.Author.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }
    var pageNumber = Math.Max(page ?? 1, 1);
    var size = Math.Clamp(pageSize ?? 10, 1, 50);
    var items = query.Skip((pageNumber - 1) * size).Take(size).ToList();
    return Results.Ok(new PagedResult<Book>(items, books.Count, pageNumber, size));
})
.WithTags("图书")
.WithSummary("获取图书列表")
.WithDescription("分页查询图书，可按书名或作者关键字过滤。")
.Produces<PagedResult<Book>>(StatusCodes.Status200OK);

// GET /api/books/{id} —— 图书详情
app.MapGet("/api/books/{id:int}", ([Description("图书编号")] int id) =>
    books.TryGetValue(id, out var book)
        ? Results.Ok(book)
        : Results.Problem(title: "图书不存在", detail: $"未找到编号为 {id} 的图书", statusCode: 404))
.WithTags("图书")
.WithSummary("获取图书详情")
.WithDescription("按图书编号获取单本图书的完整信息。")
.Produces<Book>(StatusCodes.Status200OK)
.ProducesProblem(StatusCodes.Status404NotFound);

// POST /api/books —— 新增图书
app.MapPost("/api/books", (CreateBookRequest request) =>
{
    var id = books.Count == 0 ? 1 : books.Keys.Max() + 1;
    var book = new Book(id, request.Title, request.Author ?? "", request.Isbn, request.Price, request.PublishedOn);
    books[id] = book;
    return Results.Created($"/api/books/{id}", book);
})
.WithTags("图书")
.WithSummary("新增图书")
.WithDescription("创建一本新图书，返回创建后的图书信息。")
.Accepts<CreateBookRequest>("application/json", "要创建的图书")
.Produces<Book>(StatusCodes.Status201Created)
.ProducesProblem(StatusCodes.Status400BadRequest);

// DELETE /api/books/{id} —— 删除图书
app.MapDelete("/api/books/{id:int}", ([Description("图书编号")] int id) =>
    books.Remove(id)
        ? Results.NoContent()
        : Results.Problem(title: "图书不存在", detail: $"未找到编号为 {id} 的图书", statusCode: 404))
.WithTags("图书")
.WithSummary("删除图书")
.WithDescription("按编号删除一本图书。")
.Produces(StatusCodes.Status204NoContent)
.ProducesProblem(StatusCodes.Status404NotFound);

app.Run();

/// <summary>图书</summary>
internal sealed record Book(
    [property: Description("图书编号")] int Id,
    [property: Description("书名")] string Title,
    [property: Description("作者")] string Author,
    [property: Description("ISBN（可选）")] string? Isbn,
    [property: Description("价格（元）")] decimal Price,
    [property: Description("出版日期")] DateOnly PublishedOn);

/// <summary>新增图书的请求</summary>
internal sealed record CreateBookRequest(
    [property: Description("书名")] string Title,
    [property: Description("作者")] string? Author,
    [property: Description("ISBN（可选）")] string? Isbn,
    [property: Description("价格（元）")] decimal Price,
    [property: Description("出版日期")] DateOnly PublishedOn);

/// <summary>分页结果</summary>
internal sealed record PagedResult<T>(
    [property: Description("当前页数据")] IReadOnlyList<T> Items,
    [property: Description("总条数")] int Total,
    [property: Description("当前页码")] int Page,
    [property: Description("每页条数")] int PageSize);
