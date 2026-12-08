using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QrIntegrationSystems.API.Controllers;
using QrIntegrationSystems.Application.DTOs.Business;
using QrIntegrationSystems.Application.Features;
using QrIntegrationSystems.Application.Features.Chatbot;
using QrIntegrationSystems.Domain.Entities;
using QrIntegrationSystems.Infrastructure.Configuration;
using QrIntegrationSystems.Infrastructure.Data;
using QrIntegrationSystems.Infrastructure.Features;
using QrIntegrationSystems.Infrastructure.Features.Chatbot;
using QrIntegrationSystems.Infrastructure.Services;
using Xunit;

namespace QrIntegrationSystems.EmailTests;

// İzole SQLite bellek veritabanı üzerinde dinamik paket ayarı, şifreleme, abonelik senkronu ve chatbot yetki testleri.
public sealed class PackageAndFeatureGateTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly string testBase = Path.Combine(Path.GetTempPath(), "okutye-package-tests");
    private readonly string root;
    private AppDbContext db = null!;
    private PackageConfigProtector protector = null!;
    private FeatureGateService featureGate = null!;
    private PackageService packageService = null!;
    private ChatbotService chatbotService = null!;
    private MenuService menuService = null!;
    private BusinessService businessService = null!;
    private AuthSessionStore sessions = null!;

    public PackageAndFeatureGateTests() => root = Path.Combine(testBase, Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var storage = Options.Create(new StorageOptions
        {
            AuthPath = Path.Combine(root, "auth"),
            TemplatesPath = Path.Combine(root, "templates")
        });
        var jwt = Options.Create(new JwtOptions
        {
            SecretKey = "isolated-package-test-secret-key-32-bytes-min"
        });
        sessions = new AuthSessionStore(storage);
        protector = new PackageConfigProtector(jwt);
        var templateStore = new TemplatePackageStore(storage);

        featureGate = new FeatureGateService(db);
        packageService = new PackageService(db, protector);
        chatbotService = new ChatbotService(
            db,
            featureGate,
            protector,
            Options.Create(new GroqOptions { ApiKey = "" }),
            NullLogger<ChatbotService>.Instance);
        menuService = new MenuService(db, templateStore, featureGate);
        businessService = new BusinessService(db, templateStore, sessions, protector);

        db.Businesses.Add(new Business
        {
            Id = 1,
            Name = "Mola Coffee",
            Slug = "mola-coffee",
            Email = "mola@example.com",
            IsActive = true,
            IsDeleted = false
        });
        db.Subscriptions.Add(new Subscription
        {
            Id = 1,
            BusinessId = 1,
            StartDate = DateTime.UtcNow.AddDays(-1),
            EndDate = DateTime.UtcNow.AddDays(30),
            AmountPaid = 2000m,
            IsDeleted = false
        });
        db.Categories.Add(new Category { Id = 1, BusinessId = 1, Name = "Soğuk Kahveler", IsActive = true, IsDeleted = false, SortOrder = 1 });
        db.Products.Add(new Product
        {
            Id = 1,
            BusinessId = 1,
            CategoryId = 1,
            Name = "Iced Latte",
            Description = "Yumuşak içimli soğuk sütlü kahve",
            Price = 145m,
            IsActive = true,
            IsDeleted = false,
            SortOrder = 1
        });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await db.DisposeAsync();
        await connection.DisposeAsync();
        if (Path.GetDirectoryName(Path.GetFullPath(root)) != Path.GetFullPath(testBase))
        {
            throw new InvalidOperationException("Beklenmeyen test dizini.");
        }
        if (Directory.Exists(root) == true)
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task BusinessWithoutPackageCannotAccessChatbotAndGetsEmptyFeatures()
    {
        var features = await featureGate.GetActiveFeaturesAsync(1);
        Assert.Empty(features);
        Assert.False(await featureGate.HasFeatureAsync(1, FeatureCodes.Chatbot));

        var menu = await menuService.GetMenuBySlugAsync("mola-coffee");
        Assert.NotNull(menu);
        Assert.Empty(menu!.Features);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            chatbotService.ChatWithMenuAsync("mola-coffee", new MenuChatRequestDto { Message = "Soğuk kahve öner" }));
    }

    [Fact]
    public async Task ChatbotPackageRequiresGroqApiKeyEncryptsItAndRedactsAuditLogs()
    {
        db.AuditActor = "SuperAdmin";

        // Zorunlu Groq API anahtarı olmadan reddedilmeli
        await Assert.ThrowsAsync<ValidationException>(() =>
            packageService.SyncBusinessPackagesAsync(1, new SyncBusinessPackagesDto
            {
                Packages = new List<BusinessPackageSelectionDto>
                {
                    new() { PackageId = 1, Config = new Dictionary<string, string>() }
                }
            }));

        const string sampleSecret = "gsk_test_secret_value_1234567890ABCD";
        var synced = await packageService.SyncBusinessPackagesAsync(1, new SyncBusinessPackagesDto
        {
            Packages = new List<BusinessPackageSelectionDto>
            {
                new()
                {
                    PackageId = 1,
                    Config = new Dictionary<string, string>
                    {
                        ["groqApiKey"] = sampleSecret,
                        ["groqModel"] = "openai/gpt-oss-120b"
                    }
                }
            }
        });

        Assert.Single(synced);
        Assert.True(synced[0].IsEffective);
        Assert.Equal("openai/gpt-oss-120b", synced[0].Config["groqModel"]);
        // API anahtarı asla düz metin dönmemeli; yalnızca maskeli ipucu dönmeli
        Assert.False(synced[0].Config.ContainsKey("groqApiKey"));
        Assert.Equal("gsk_…ABCD", synced[0].SecretHints["groqApiKey"]);

        // DB'de şifreli (enc:v1:...) saklanmalı
        var rawRow = await db.BusinessPackages.AsNoTracking().SingleAsync(bp => bp.BusinessId == 1 && bp.PackageId == 1);
        Assert.NotNull(rawRow.ConfigJson);
        Assert.DoesNotContain(sampleSecret, rawRow.ConfigJson!);
        Assert.Contains("enc:v1:", rawRow.ConfigJson!);

        // Audit log'da bile ConfigJson gizlenmeli
        var auditLog = await db.Logs.SingleAsync(l => l.EntityType == nameof(BusinessPackage));
        Assert.DoesNotContain(sampleSecret, auditLog.NewValues ?? "");
        Assert.DoesNotContain("enc:v1:", auditLog.NewValues ?? "");
        Assert.Contains("YAPILANDIRMA", auditLog.NewValues ?? "");

        // Yalnızca model değiştirildiğinde mevcut şifreli anahtar korunmalı
        var updatedModel = await packageService.SyncBusinessPackagesAsync(1, new SyncBusinessPackagesDto
        {
            Packages = new List<BusinessPackageSelectionDto>
            {
                new()
                {
                    PackageId = 1,
                    Config = new Dictionary<string, string>
                    {
                        ["groqModel"] = "openai/gpt-oss-20b"
                    }
                }
            }
        });
        Assert.Equal("openai/gpt-oss-20b", updatedModel[0].Config["groqModel"]);
        Assert.Equal("gsk_…ABCD", updatedModel[0].SecretHints["groqApiKey"]);

        // Kısmi metin eşleşmesi olmamalı ("chat" != "chatbot")
        Assert.True(await featureGate.HasFeatureAsync(1, FeatureCodes.Chatbot));
        Assert.False(await featureGate.HasFeatureAsync(1, "chat"));
    }

    [Fact]
    public async Task PackageAutomaticallyDeactivatesWhenBusinessSubscriptionExpiresAndResumesOnRenewal()
    {
        await packageService.SyncBusinessPackagesAsync(1, new SyncBusinessPackagesDto
        {
            Packages = new List<BusinessPackageSelectionDto>
            {
                new()
                {
                    PackageId = 1,
                    Config = new Dictionary<string, string> { ["groqApiKey"] = "gsk_demo_key_999999" }
                }
            }
        });

        Assert.True(await featureGate.HasFeatureAsync(1, FeatureCodes.Chatbot));

        // İşletmenin ana aboneliği sona erdiğinde paket de otomatik devre dışı kalmalı
        var sub = await db.Subscriptions.FindAsync(1);
        sub!.EndDate = DateTime.UtcNow.AddMinutes(-10);
        await db.SaveChangesAsync();

        Assert.False(await featureGate.HasFeatureAsync(1, FeatureCodes.Chatbot));
        var packagesAfterExpiry = await packageService.GetBusinessPackagesAsync(1);
        Assert.Single(packagesAfterExpiry);
        Assert.False(packagesAfterExpiry[0].IsEffective);
        Assert.Null(packagesAfterExpiry[0].SubscriptionEndDate);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            chatbotService.ChatWithMenuAsync("mola-coffee", new MenuChatRequestDto { Message = "Kahve öner" }));

        // Abonelik yenilendiğinde pakete dokunmadan otomatik geri açılmalı
        db.Subscriptions.Add(new Subscription
        {
            BusinessId = 1,
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(3),
            AmountPaid = 2500m,
            IsDeleted = false
        });
        await db.SaveChangesAsync();

        Assert.True(await featureGate.HasFeatureAsync(1, FeatureCodes.Chatbot));
        var packagesAfterRenewal = await packageService.GetBusinessPackagesAsync(1);
        Assert.True(packagesAfterRenewal[0].IsEffective);
    }

    [Fact]
    public async Task MultiplePackagesAndBundleFeaturesMergeAndDeactivateCleanly()
    {
        db.Packages.Add(new Package
        {
            Id = 2,
            Code = "gold-bundle",
            Name = "Gold Paket",
            Features = "chatbot, multi_language, analytics",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        await packageService.SyncBusinessPackagesAsync(1, new SyncBusinessPackagesDto
        {
            Packages = new List<BusinessPackageSelectionDto>
            {
                new()
                {
                    PackageId = 1,
                    Config = new Dictionary<string, string> { ["groqApiKey"] = "gsk_bundle_key_1234" }
                },
                new() { PackageId = 2 }
            }
        });

        var merged = await featureGate.GetActiveFeaturesAsync(1);
        Assert.Equal(new[] { "analytics", "chatbot", "multi_language" }, merged);

        // Paketleri kaldırıp tekrar ekleme (unique index çakışması yapmamalı, eski şifreli anahtar korunabilmeli)
        await packageService.SyncBusinessPackagesAsync(1, new SyncBusinessPackagesDto { Packages = new() });
        Assert.Empty(await featureGate.GetActiveFeaturesAsync(1));

        await packageService.SyncBusinessPackagesAsync(1, new SyncBusinessPackagesDto
        {
            Packages = new List<BusinessPackageSelectionDto> { new() { PackageId = 1 } }
        });
        Assert.Equal(new[] { "chatbot" }, await featureGate.GetActiveFeaturesAsync(1));
    }

    [Fact]
    public async Task FallbackRecommendationWorksWhenGroqIsUnreachableAndPackageIsActive()
    {
        // Yedek öneri testi için boş ConfigSchema'lı test paketi
        db.Packages.Add(new Package
        {
            Id = 3,
            Code = "chatbot-local-fallback",
            Name = "Test Fallback",
            Features = "chatbot",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        await packageService.SyncBusinessPackagesAsync(1, new SyncBusinessPackagesDto
        {
            Packages = new List<BusinessPackageSelectionDto> { new() { PackageId = 3 } }
        });

        var chatResponse = await chatbotService.ChatWithMenuAsync("mola-coffee", new MenuChatRequestDto { Message = "Soğuk kahve öner" });
        Assert.NotNull(chatResponse);
        Assert.Single(chatResponse!.Recommendations);
        Assert.Equal("Iced Latte", chatResponse.Recommendations[0].Name);
    }

    [Fact]
    public void PackageControllerIsRestrictedToSuperAdminRole()
    {
        var attr = typeof(PackageController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(attr);
        Assert.Equal("SuperAdmin", attr!.Roles);
    }

    [Fact]
    public async Task BusinessEmailUpdateSucceedsWhenExistingTemplateFilesAreMissingLocally()
    {
        db.Templates.Add(new Template { Id = 10, Name = "Mola", FolderName = "mola-coffee", CreatedAt = DateTime.UtcNow });
        var biz = await db.Businesses.FindAsync(1);
        biz!.TemplateId = 10;
        await db.SaveChangesAsync();

        var updated = await businessService.UpdateAsync(1, new UpdateBusinessDto
        {
            Name = "Mola Coffee",
            Email = "yeni@example.com",
            TemplateId = 10
        });
        Assert.Equal("yeni@example.com", updated.Email);

        db.Templates.Add(new Template { Id = 11, Name = "Eksik", FolderName = "eksik-sablon", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ValidationException>(() =>
            businessService.UpdateAsync(1, new UpdateBusinessDto
            {
                Name = "Mola Coffee",
                Email = "yeni@example.com",
                TemplateId = 11
            }));
    }
}
