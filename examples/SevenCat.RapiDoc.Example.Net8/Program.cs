// .NET 8 示例：
//   dotnet run --project examples/SevenCat.RapiDoc.Example.Net8 --urls http://localhost:4408
//   打开 http://localhost:4408/apidoc —— 浅色主题（color-scheme="light"）、中文界面
//
// .NET 8 没有内置的 AddOpenApi()/MapOpenApi()，这里用 Swashbuckle 生成 OpenAPI 文档，
// 接口说明用 Swashbuckle 的注解特性写中文。

using Swashbuckle.AspNetCore.Annotations;
using Swashbuckle.AspNetCore.SwaggerGen;
using Microsoft.OpenApi.Models;
using SevenCat.RapiDoc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "图书管理 API",
        Version = "v1",
        Description = "演示 SevenCat.RapiDoc 的中文文档与浅色主题：查询、新增、删除图书。",
    });
    options.EnableAnnotations();
    // 最小 API 的参数没有注解可写说明，这里按参数名补中文描述
    options.OperationFilter<ChineseParameterDescriptions>();
});

var app = builder.Build();

app.UseSwagger(); // OpenAPI 文档：/swagger/v1/swagger.json

// 浅色主题 + 中文界面：
//   color-scheme="light"  —— RapiDoc 自身的浅色调（默认是深色 dark）
//   language="zh"         —— 中文界面文本（本包默认就会补上 language="zh"，这里写出来便于理解）
//   页面 <html lang> 默认也是 zh（由 options.Lang 控制）
app.MapRapiDoc(options =>
{
    options.Title = "图书管理 API";
    options.SpecUrl = "/swagger/v1/swagger.json"; // 指向 Swashbuckle 的文档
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
app.MapGet("/api/books", (string? keyword, int? page, int? pageSize) =>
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
.WithMetadata(new SwaggerOperationAttribute("获取图书列表", "分页查询图书，可按书名或作者关键字过滤。") { Tags = new[] { "图书" } })
.Produces<PagedResult<Book>>(StatusCodes.Status200OK);

// GET /api/books/{id} —— 图书详情
app.MapGet("/api/books/{id:int}", (int id) =>
    books.TryGetValue(id, out var book)
        ? Results.Ok(book)
        : Results.Problem(title: "图书不存在", detail: $"未找到编号为 {id} 的图书", statusCode: 404))
.WithMetadata(new SwaggerOperationAttribute("获取图书详情", "按图书编号获取单本图书的完整信息。") { Tags = new[] { "图书" } })
.Produces<Book>(StatusCodes.Status200OK)
.ProducesProblem(StatusCodes.Status404NotFound)
.WithMetadata(new SwaggerResponseAttribute(200, "图书详情"))
.WithMetadata(new SwaggerResponseAttribute(404, "图书不存在"));

// POST /api/books —— 新增图书
app.MapPost("/api/books", (CreateBookRequest request) =>
{
    var id = books.Count == 0 ? 1 : books.Keys.Max() + 1;
    var book = new Book(id, request.Title, request.Author ?? "", request.Isbn, request.Price, request.PublishedOn);
    books[id] = book;
    return Results.Created($"/api/books/{id}", book);
})
.WithMetadata(new SwaggerOperationAttribute("新增图书", "创建一本新图书，返回创建后的图书信息。") { Tags = new[] { "图书" } })
.Accepts<CreateBookRequest>("application/json", "要创建的图书")
.Produces<Book>(StatusCodes.Status201Created)
.ProducesProblem(StatusCodes.Status400BadRequest)
.WithMetadata(new SwaggerResponseAttribute(201, "创建成功"))
.WithMetadata(new SwaggerResponseAttribute(400, "请求参数有误"));

// DELETE /api/books/{id} —— 删除图书
app.MapDelete("/api/books/{id:int}", (int id) =>
    books.Remove(id)
        ? Results.NoContent()
        : Results.Problem(title: "图书不存在", detail: $"未找到编号为 {id} 的图书", statusCode: 404))
.WithMetadata(new SwaggerOperationAttribute("删除图书", "按编号删除一本图书。") { Tags = new[] { "图书" } })
.Produces(StatusCodes.Status204NoContent)
.ProducesProblem(StatusCodes.Status404NotFound)
.WithMetadata(new SwaggerResponseAttribute(204, "删除成功"))
.WithMetadata(new SwaggerResponseAttribute(404, "图书不存在"));

app.Run();

/// <summary>图书</summary>
internal sealed record Book(
    [property: SwaggerSchema(Description = "图书编号")] int Id,
    [property: SwaggerSchema(Description = "书名")] string Title,
    [property: SwaggerSchema(Description = "作者")] string Author,
    [property: SwaggerSchema(Description = "ISBN（可选）")] string? Isbn,
    [property: SwaggerSchema(Description = "价格（元）")] decimal Price,
    [property: SwaggerSchema(Description = "出版日期")] DateOnly PublishedOn);

/// <summary>新增图书的请求</summary>
internal sealed record CreateBookRequest(
    [property: SwaggerSchema(Description = "书名")] string Title,
    [property: SwaggerSchema(Description = "作者")] string? Author,
    [property: SwaggerSchema(Description = "ISBN（可选）")] string? Isbn,
    [property: SwaggerSchema(Description = "价格（元）")] decimal Price,
    [property: SwaggerSchema(Description = "出版日期")] DateOnly PublishedOn);

/// <summary>分页结果</summary>
internal sealed record PagedResult<T>(
    [property: SwaggerSchema(Description = "当前页数据")] IReadOnlyList<T> Items,
    [property: SwaggerSchema(Description = "总条数")] int Total,
    [property: SwaggerSchema(Description = "当前页码")] int Page,
    [property: SwaggerSchema(Description = "每页条数")] int PageSize);

/// <summary>按参数名为 OpenAPI 文档中的参数补中文说明。</summary>
internal sealed class ChineseParameterDescriptions : IOperationFilter
{
    private static readonly Dictionary<string, string> Descriptions = new()
    {
        ["keyword"] = "书名或作者关键字（模糊匹配，可为空）",
        ["page"] = "页码，从 1 开始",
        ["pageSize"] = "每页条数，1~50",
        ["id"] = "图书编号",
    };

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        foreach (var parameter in operation.Parameters)
        {
            if (Descriptions.TryGetValue(parameter.Name, out var description))
            {
                parameter.Description = description;
            }
        }
    }
}
