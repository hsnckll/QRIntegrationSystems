using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using QrIntegrationSystems.API;
using QrIntegrationSystems.API.Controllers;
using QrIntegrationSystems.Domain.Entities;
using QrIntegrationSystems.Infrastructure.Data;
using Xunit;

namespace QrIntegrationSystems.EmailTests;

public sealed class MenuImportTests
{
    [Fact]
    public async Task ResearchUsesReturnedSourcesAndRejectsAnUnsupportedCalorieValue()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MenuImport:GeminiApiKey"] = "gemini-test-key",
            ["MenuImport:TavilyApiKey"] = "tavily-test-key"
        }).Build();
        using var search = new HttpClient(new TestHandler(async (request, ct) =>
        {
            Assert.Equal("/search", request.RequestUri!.AbsolutePath);
            Assert.Equal("tavily-test-key", request.Headers.Authorization?.Parameter);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var query = body.RootElement.GetProperty("query").GetString()!;
            if (query.StartsWith("Ayran", StringComparison.Ordinal))
            {
                Assert.DoesNotContain("malzemeleri", query);
                return new { results = new[] { new { url = "https://example.test/ayran", content = "Ayran, 35 kcal / 100 ml." } } };
            }
            Assert.Contains("Adana kebap", query);
            return new { results = new[] { new { url = "https://example.test/recipe", content = "Dana ve kuzu eti. 240 kcal / 100 g." } } };
        })) { BaseAddress = new Uri("https://api.tavily.com/") };
        using var ai = new HttpClient(new TestHandler(async (request, ct) =>
        {
            var body = await request.Content!.ReadAsStringAsync(ct);
            Assert.Contains("240 kcal", body);
            return new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new {
                text = """
                  {"items":[
                    {"id":1,"ingredients":["Dana eti","Kuzu eti"],"ingredientSource":1,"energyExcerpt":"240 kcal / 100 g","energySource":1},
                    {"id":2,"ingredients":["Dana eti","Kuzu eti"],"ingredientSource":8,"energyExcerpt":"580 kcal / porsiyon","energySource":1},
                    {"id":3,"ingredients":["Yoğurt","Su","Tuz"],"ingredientSource":1,"energyExcerpt":"35 kcal / 100 ml","energySource":1}
                  ]}
                  """
            } } } } } };
        })) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/") };
        var gemini = new MenuImportAi(ai, config, NullLogger<MenuImportAi>.Instance);
        var service = new MenuImportResearch(search, config, gemini);
        var suggestions = await service.FindAsync(
            [new(1, "Adana kebap", "Kebap", true, true), new(2, "Adana kebap dürüm", "Dürüm", true, true),
                new(3, "Ayran", "İçecekler", false, true)], default);
        Assert.Equal(2, suggestions.Count);
        var result = Assert.Single(suggestions, item => item.Id == 1);
        Assert.Equal("240 kcal / 100 g", result.Energy);
        Assert.Equal("https://example.test/recipe", result.EnergyUrl);
        Assert.Equal("https://example.test/recipe", result.IngredientUrl);
        Assert.Equal(new[] { "Dana eti", "Kuzu eti" }, result.Ingredients);
        var drink = Assert.Single(suggestions, item => item.Id == 3);
        Assert.Equal("35 kcal / 100 ml", drink.Energy);
        Assert.Null(drink.Ingredients);
    }

    private sealed class TestHandler(Func<HttpRequestMessage, CancellationToken, Task<object>> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(await respond(request, cancellationToken)) };
    }

    [Fact]
    public async Task GeminiReadsInlinePhotoWithStructuredOutputAndPreservesUnreadablePrice()
    {
        using var handler = new GeminiMenuHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/") };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MenuImport:GeminiApiKey"] = "test-key"
        }).Build();
        var service = new MenuImportAi(http, config, NullLogger<MenuImportAi>.Instance);
        var menu = await service.ExtractAsync([("image/jpeg", "YWJj")], default);
        Assert.Equal(2, menu.Items.Length);
        Assert.Equal(125.50m, menu.Items[0].Price);
        Assert.Equal(new[] { "Kaşar", "ekmek" }, menu.Items[0].Ingredients);
        Assert.Equal("320 kcal / porsiyon", menu.Items[0].Energy);
        Assert.Null(menu.Items[1].Price);
        Assert.Null(menu.Items[1].Ingredients);
        Assert.Null(menu.Items[1].Energy);
    }

    private sealed class GeminiMenuHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/v1beta/models/gemini-3.5-flash-lite:generateContent", request.RequestUri!.AbsolutePath);
            Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var photo = body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("inlineData");
            Assert.Equal("image/jpeg", photo.GetProperty("mimeType").GetString());
            Assert.Equal("YWJj", photo.GetProperty("data").GetString());
            Assert.Equal("application/json", body.RootElement.GetProperty("generationConfig").GetProperty("responseMimeType").GetString());
            var fields = body.RootElement.GetProperty("generationConfig").GetProperty("responseJsonSchema")
                .GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("required");
            Assert.Contains(fields.EnumerateArray(), field => field.GetString() == "ingredients");
            Assert.Contains(fields.EnumerateArray(), field => field.GetString() == "energy");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { candidates = new[] { new {
                    finishReason = "STOP", content = new { parts = new[] { new {
                        text = """{"items":[{"category":"Tostlar","name":"Tost","price":125.50,"description":null,"ingredients":["Kaşar","ekmek"],"energy":"320 kcal / porsiyon"},{"category":"Tostlar","name":"Karışık Tost","price":null,"description":null,"ingredients":null,"energy":null}]}"""
                    } } }
                } } })
            };
        }
    }

    [Fact]
    public async Task ImportValidatesAllRowsAndReusesCategoriesWithoutOverwritingProducts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.Businesses.AddRange(
            new Business { Id = 1, Name = "First", Slug = "first", Email = "first@example.test" },
            new Business { Id = 2, Name = "Second", Slug = "second", Email = "second@example.test" });
        var category = new Category { BusinessId = 1, Name = "İçecekler", SortOrder = 4 };
        db.Products.Add(new Product { BusinessId = 1, Category = category, Name = "Çay", Price = 40, SortOrder = 3 });
        db.Categories.Add(new Category { BusinessId = 2, Name = "Tatlılar" });
        await db.SaveChangesAsync();
        db.AuditActor = "SuperAdmin";

        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?businessId=1");
        context.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "SuperAdmin")], "test"));
        var scope = new BusinessScopeResolver(new HttpContextAccessor { HttpContext = context });
        var controller = new MenuImportController(db, scope, null!);
        var rows = new MenuImportRow[]
        {
            new() { Category = "İÇECEKLER", Name = "ÇAY", Price = 500 },
            new() { Category = "İçecekler", Name = "Soda", Price = 42.50m },
            new() { Category = "Tatlılar", Name = "Sütlaç", Price = 100 },
        };

        Assert.IsType<BadRequestObjectResult>(await controller.Commit([.. rows, new() { Category = "Hatalı", Name = "Ürün" }], default));
        Assert.Equal(1, await db.Products.CountAsync());
        Assert.IsType<OkObjectResult>(await controller.Commit(rows, default));
        Assert.IsType<OkObjectResult>(await controller.Commit(rows, default));
        Assert.Equal(3, await db.Products.CountAsync());
        Assert.Equal(2, await db.Categories.CountAsync(c => c.BusinessId == 1));
        Assert.Equal(1, await db.Categories.CountAsync(c => c.BusinessId == 2));
        Assert.Equal(40m, (await db.Products.SingleAsync(p => p.Name == "Çay")).Price);
        Assert.Equal(4, (await db.Products.SingleAsync(p => p.Name == "Soda")).SortOrder);
        Assert.Equal(3, await db.Logs.CountAsync());
    }
}
