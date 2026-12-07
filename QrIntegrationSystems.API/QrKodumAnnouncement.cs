using System.Net.Mail;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QrIntegrationSystems.Application.Interfaces;
using QrIntegrationSystems.Domain.Entities;
using QrIntegrationSystems.Infrastructure.Data;

namespace QrIntegrationSystems.API;

public sealed class QrKodumAnnouncement(AppDbContext db, IEmailService email, ILogger<QrKodumAnnouncement> logger)
{
    private const string Campaign = "QrKodumAnnouncementV1";
    private const long CampaignLock = 75904130211601;
    private const string Subject = "Okut Ye işletme panelinde yeni: QR Kodum";
    private const string Text = """
        Merhaba,

        İşletme panelinize QR Kodum bölümü eklendi. İşletmenize tanımlı menü QR kodunu bu bölümde görüntüleyebilir, masa kartlarında ve diğer baskılarda kullanmak üzere PNG olarak indirebilirsiniz.

        https://okutye.com.tr/ adresinden giriş yapın. Sol menüde QR Kodum’u açıp PNG indir’i seçin.

        Okut Ye Ekibi
        """;

    private const string Html = """
        <!doctype html>
        <html lang="tr">
        <body style="margin:0;padding:24px;background:#f2f6fc;color:#14243f;font:16px/1.6 Arial,sans-serif">
          <div style="max-width:560px;margin:auto;padding:24px;background:#fff;border-radius:12px">
            <h1 style="margin:0 0 16px;font-size:24px;line-height:1.3">İşletme panelinizde yeni: QR Kodum</h1>
            <p>Merhaba,</p>
            <p>İşletmenize tanımlı menü QR kodunu artık panelinizde görüntüleyebilir, masa kartlarında ve diğer baskılarda kullanmak üzere PNG olarak indirebilirsiniz.</p>
            <p>Giriş yaptıktan sonra sol menüden <strong>QR Kodum</strong> bölümünü açın ve <strong>PNG indir</strong> seçeneğini kullanın.</p>
            <p><a href="https://okutye.com.tr/" style="display:inline-block;padding:12px 18px;background:#0756cf;color:#fff;border-radius:8px;font-weight:bold;text-decoration:none">İşletme paneline giriş</a></p>
            <p>Okut Ye Ekibi</p>
          </div>
        </body>
        </html>
        """;

    public async Task SendAsync(CancellationToken cancellationToken)
    {
        var audience = await GetAudienceAsync(cancellationToken);
        var processed = await Entries().Where(entry => entry.EntityId != 0)
            .Select(entry => entry.BusinessId).ToListAsync(cancellationToken);

        foreach (var businessId in audience.Except(processed))
        {
            var (delivery, address) = await ClaimAsync(businessId, cancellationToken);
            if (delivery is null || address is null) continue;

            try
            {
                await email.SendAsync(address, Subject, Html, Text);
                delivery.Action = "QR Kodum duyurusu gönderildi";
            }
            catch (Exception ex)
            {
                delivery.Action = "QR Kodum duyurusu gönderilemedi";
                logger.LogWarning(ex, "QR Kodum duyurusu işletme {BusinessId} için tamamlanamadı.", businessId);
            }

            await db.SaveChangesAsync(CancellationToken.None);
            db.Entry(delivery).State = EntityState.Detached;
        }
    }

    private async Task<int[]> GetAudienceAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginCampaignTransactionAsync(cancellationToken);
        var manifest = await Entries().AsNoTracking().SingleOrDefaultAsync(entry => entry.EntityId == 0, cancellationToken);
        if (manifest is not null)
            return JsonSerializer.Deserialize<Audience>(manifest.NewValues!)!.BusinessIds;

        var anchor = await db.Businesses.OrderBy(b => b.Id).Select(b => (int?)b.Id).FirstOrDefaultAsync(cancellationToken);
        if (anchor is null) return [];

        var businesses = await db.Businesses.AsNoTracking()
            .Where(b => b.IsActive && !b.IsDeleted && b.Email.Trim() != "")
            .OrderBy(b => b.Id).Select(b => new { b.Id, b.Email }).ToListAsync(cancellationToken);
        var ids = businesses.DistinctBy(b => b.Email.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(b => b.Id).ToArray();
        var entry = NewEntry(anchor.Value, 0, "QR Kodum duyurusu için alıcılar belirlendi");
        entry.NewValues = JsonSerializer.Serialize(new Audience(ids));
        db.Logs.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        db.Entry(entry).State = EntityState.Detached;
        return ids;
    }

    private async Task<(Log? Delivery, string? Address)> ClaimAsync(int businessId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginCampaignTransactionAsync(cancellationToken);
        if (await Entries().AnyAsync(entry => entry.EntityId == businessId, cancellationToken))
            return (null, null);

        var business = await db.Businesses.AsNoTracking().SingleOrDefaultAsync(b => b.Id == businessId, cancellationToken);
        if (business is null) return (null, null);
        var address = business.IsActive && !business.IsDeleted && MailAddress.TryCreate(business.Email.Trim(), out var parsed)
            ? parsed.Address : null;
        var entry = NewEntry(businessId, businessId, address is null
            ? "QR Kodum duyurusu atlandı" : "QR Kodum duyurusu gönderime alındı");

        // Reserve before SMTP. After an interrupted send we cannot assume the mail server rejected it.
        db.Logs.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (entry, address);
    }

    private async Task<IDbContextTransaction> BeginCampaignTransactionAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (db.Database.IsNpgsql())
                await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock({CampaignLock})", cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private IQueryable<Log> Entries() => db.Logs.Where(entry => entry.EntityType == Campaign);

    private static Log NewEntry(int businessId, int entityId, string action) => new()
    {
        BusinessId = businessId, EntityId = entityId, EntityType = Campaign,
        ActorType = "System", Action = action, CreatedAt = DateTime.UtcNow
    };

    private sealed record Audience(int[] BusinessIds);
}
