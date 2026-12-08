using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using QrIntegrationSystems.Application.Interfaces;
using QrIntegrationSystems.Domain.Entities;
using QrIntegrationSystems.Infrastructure.Data;
using SkiaSharp;

namespace QrIntegrationSystems.API.Controllers;

[ApiController, Route("api/menu-import"), Authorize(Roles = "SuperAdmin")]
public sealed class MenuImportController(
    AppDbContext db, IBusinessScopeResolver scope, MenuImportAi ai) : ControllerBase
{
    private const int MaxPageBytes = 4 * 1024 * 1024;
    private const int MaxTotalBytes = 14 * 1024 * 1024;
    private const int MaxItems = 160;
    private static readonly StringComparer MenuNames = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);

    [HttpPost("extract"), EnableRateLimiting("uploads"), RequestSizeLimit(MaxTotalBytes + 65536)]
    public async Task<IActionResult> Extract([FromForm] List<IFormFile> pages, CancellationToken ct)
    {
        if (!await BusinessExistsAsync(scope.ResolveSelectedBusiness(), ct)) return NotFound();
        if (pages.Count is < 1 or > 4 || pages.Any(page => page.Length is <= 0 or > MaxPageBytes))
            return BadRequest(new { message = "Her biri en fazla 4 MB olan 1–4 menü fotoğrafı seçin." });
        if (pages.Sum(page => page.Length) > MaxTotalBytes)
            return BadRequest(new { message = "Menü fotoğraflarının toplam boyutu en fazla 14 MB olabilir." });

        var images = new List<(string MimeType, string Data)>(pages.Count);
        foreach (var page in pages)
        {
            using var buffer = new MemoryStream((int)page.Length);
            await page.CopyToAsync(buffer, ct);
            buffer.Position = 0;
            using var codec = SKCodec.Create(buffer);
            var mime = codec?.EncodedFormat switch
            {
                SKEncodedImageFormat.Jpeg => "image/jpeg",
                SKEncodedImageFormat.Png => "image/png",
                SKEncodedImageFormat.Webp => "image/webp",
                _ => null
            };
            if (codec == null || mime == null || (long)codec.Info.Width * codec.Info.Height > 25_000_000)
                return BadRequest(new { message = "Geçerli bir JPEG, PNG veya WebP menü fotoğrafı seçin (en fazla 25 MP)." });
            images.Add((mime, Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length)));
        }

        try
        {
            var result = await ai.ExtractAsync(images, ct);
            var count = result.Items?.Length ?? 0;
            if (count == 0) return UnprocessableEntity(new { message = "Fotoğraflarda ürün bulunamadı. Daha net bir fotoğraf deneyin." });
            if (count > MaxItems) return UnprocessableEntity(new { message = $"Bir defada en fazla {MaxItems} ürün aktarılabilir. Menü sayfalarını gruplara ayırın." });
            return Ok(result);
        }
        catch (MenuImportAiException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }

    [HttpPost("research"), EnableRateLimiting("uploads")]
    public async Task<IActionResult> Research(MenuImportResearch.Query[] rows,
        [FromServices] MenuImportResearch research, CancellationToken ct)
    {
        if (rows.Length is < 1 or > 5 || rows.Any(row => row == null || string.IsNullOrWhiteSpace(row.Name))
            || rows.Select(row => row.Id).Distinct().Count() != rows.Length)
            return BadRequest(new { message = "Araştırmak için en fazla beş geçerli ürün gönderin." });
        if (!await BusinessExistsAsync(scope.ResolveSelectedBusiness(), ct)) return NotFound();

        try { return Ok(await research.FindAsync(rows, ct)); }
        catch (MenuImportAiException ex) { return StatusCode(ex.Status, new { message = ex.Message, retryable = ex.Retryable }); }
    }

    [HttpPost("commit")]
    public async Task<IActionResult> Commit(MenuImportRow[] rows, CancellationToken ct)
    {
        var businessId = scope.ResolveSelectedBusiness();
        if (rows.Length is < 1 or > MaxItems || rows.Any(row => row == null || string.IsNullOrWhiteSpace(row.Name)
            || string.IsNullOrWhiteSpace(row.Category) || row.Price is not decimal price || price < 0
            || price > 100_000_000 || decimal.Round(price, 2) != price))
            return BadRequest(new { message = "Aktarılacak ürünlerin kategori, ürün adı ve en fazla iki ondalıklı fiyat bilgilerini kontrol edin." });

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if (!await BusinessExistsAsync(businessId, ct)) return NotFound();

            var existingCategories = await db.Categories.Where(c => c.BusinessId == businessId && !c.IsDeleted)
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync(ct);
            var categories = new Dictionary<string, Category>(MenuNames);
            foreach (var category in existingCategories) categories.TryAdd(category.Name.Trim().Normalize(), category);

            var existingProducts = await db.Products.Where(p => p.BusinessId == businessId && !p.IsDeleted)
                .Select(p => new { p.CategoryId, p.Name, p.SortOrder }).ToListAsync(ct);
            var productNames = existingProducts.ToLookup(p => p.CategoryId);
            var namesByCategory = new Dictionary<Category, HashSet<string>>();
            var sortByCategory = new Dictionary<Category, int>();
            var nextCategoryOrder = existingCategories.Select(c => c.SortOrder).DefaultIfEmpty(-1).Max() + 1;
            var now = DateTime.UtcNow;
            var added = 0;
            var addedCategories = 0;

            foreach (var row in rows)
            {
                var categoryName = row.Category.Trim();
                if (!categories.TryGetValue(categoryName.Normalize(), out var category))
                {
                    category = new Category { Name = categoryName, BusinessId = businessId, SortOrder = nextCategoryOrder++, CreatedAt = now };
                    categories.Add(categoryName.Normalize(), category);
                    db.Categories.Add(category);
                    addedCategories++;
                }
                if (!namesByCategory.TryGetValue(category, out var names))
                {
                    var current = productNames[category.Id];
                    namesByCategory.Add(category, names = new HashSet<string>(current.Select(p => p.Name.Trim().Normalize()), MenuNames));
                    sortByCategory.Add(category, current.Select(p => p.SortOrder).DefaultIfEmpty(-1).Max() + 1);
                }
                if (!names.Add(row.Name.Trim().Normalize())) continue;

                db.Products.Add(new Product
                {
                    BusinessId = businessId, Category = category, Name = row.Name.Trim(),
                    Description = row.Description?.Trim(), Price = row.Price!.Value,
                    SortOrder = sortByCategory[category]++, CreatedAt = now
                });
                added++;
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Ok(new { added, addedCategories, skipped = rows.Length - added });
        }
        catch (Exception ex) when ((ex as PostgresException ?? ex.InnerException as PostgresException)?.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            return Conflict(new { message = "Menü aynı anda değiştirildi. Aktarımı yeniden deneyin." });
        }
    }

    private Task<bool> BusinessExistsAsync(int businessId, CancellationToken ct) =>
        db.Businesses.AnyAsync(b => b.Id == businessId && !b.IsDeleted, ct);
}

public sealed class MenuImportRow
{
    [Required, StringLength(120)]
    public string Name { get; init; } = "";
    [Required, StringLength(120)]
    public string Category { get; init; } = "";
    [StringLength(2000)]
    public string? Description { get; init; }
    [Required, Range(typeof(decimal), "0", "100000000")]
    public decimal? Price { get; init; }
}
