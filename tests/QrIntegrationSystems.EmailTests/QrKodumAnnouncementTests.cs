using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using QrIntegrationSystems.API;
using QrIntegrationSystems.Application.Interfaces;
using QrIntegrationSystems.Domain.Entities;
using QrIntegrationSystems.Infrastructure.Data;
using Xunit;

namespace QrIntegrationSystems.EmailTests;

public sealed class QrKodumAnnouncementTests
{
    [Fact]
    public async Task SendsToTheActiveAudienceOnceAndContinuesOnSmtpFailure()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        db.Businesses.AddRange(
            MakeBusiness("fail"),
            MakeBusiness("active"),
            new Business { Name = "Duplicate", Slug = "duplicate", Email = " ACTIVE@example.test " },
            MakeBusiness("inactive", active: false),
            MakeBusiness("deleted", deleted: true));
        await db.SaveChangesAsync();

        var mail = new RecordingEmail();
        await new QrKodumAnnouncement(db, mail, NullLogger<QrKodumAnnouncement>.Instance).SendAsync(default);

        Assert.Equal(new[] { "fail@example.test", "active@example.test" }, mail.Attempts);
        Assert.Single(await db.Logs.Where(l => l.Action == "QR Kodum duyurusu gönderildi").ToListAsync());
        Assert.Single(await db.Logs.Where(l => l.Action == "QR Kodum duyurusu gönderilemedi").ToListAsync());

        db.Businesses.Add(MakeBusiness("new"));
        await db.SaveChangesAsync();
        await using var secondContext = new AppDbContext(options);
        await new QrKodumAnnouncement(secondContext, mail, NullLogger<QrKodumAnnouncement>.Instance).SendAsync(default);

        Assert.Equal(2, mail.Attempts.Count);
    }

    [Theory]
    [InlineData("<html><body>Önceki işletme paneli</body></html>", false)]
    [InlineData("""<meta name="okutye-release" content="qr-kodum-v1">""", true)]
    public async Task WorkerWaitsForTheReleaseMarker(string frontendHtml, bool sends)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        db.Businesses.Add(MakeBusiness("active"));
        await db.SaveChangesAsync();

        var mail = new RecordingEmail();
        await using var services = new ServiceCollection()
            .AddScoped(_ => new QrKodumAnnouncement(db, mail, NullLogger<QrKodumAnnouncement>.Instance))
            .BuildServiceProvider();
        var frontend = new StubFrontend(frontendHtml);
        using var worker = new QrKodumAnnouncementWorker(
            services.GetRequiredService<IServiceScopeFactory>(), frontend, NullLogger<QrKodumAnnouncementWorker>.Instance);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StartAsync(timeout.Token);
        await frontend.Requested.Task.WaitAsync(timeout.Token);
        if (sends) await worker.ExecuteTask!.WaitAsync(timeout.Token);
        await worker.StopAsync(timeout.Token);

        Assert.Equal(sends ? new[] { "active@example.test" } : Array.Empty<string>(), mail.Attempts);
    }

    private static Business MakeBusiness(string slug, bool active = true, bool deleted = false) =>
        new() { Name = slug, Slug = slug, Email = $"{slug}@example.test", IsActive = active, IsDeleted = deleted };

    private sealed class RecordingEmail : IEmailService
    {
        public List<string> Attempts { get; } = [];

        public Task SendAsync(string toEmail, string subject, string body, string? textBody = null)
        {
            Attempts.Add(toEmail);
            Assert.Contains("QR Kodum", subject);
            Assert.Contains("https://okutye.com.tr/", body);
            Assert.Contains("PNG indir", textBody);
            return toEmail == "fail@example.test" ? Task.FromException(new InvalidOperationException("Fake SMTP failure")) : Task.CompletedTask;
        }
    }

    private sealed class StubFrontend(string html) : HttpMessageHandler, IHttpClientFactory
    {
        public TaskCompletionSource Requested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public HttpClient CreateClient(string name) => new(this);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested.TrySetResult();
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(html) });
        }
    }
}
