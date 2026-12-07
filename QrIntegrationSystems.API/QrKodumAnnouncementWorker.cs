namespace QrIntegrationSystems.API;

public sealed class QrKodumAnnouncementWorker(
    IServiceScopeFactory scopes,
    IHttpClientFactory clients,
    ILogger<QrKodumAnnouncementWorker> logger) : BackgroundService
{
    private const string ReleaseMarker = """<meta name="okutye-release" content="qr-kodum-v1">""";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var frontend = clients.CreateClient(nameof(QrKodumAnnouncementWorker));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var html = await frontend.GetStringAsync("https://okutye.com.tr/customer.html?release=qr-kodum-v1", stoppingToken);
                if (html.Contains(ReleaseMarker, StringComparison.Ordinal))
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<QrKodumAnnouncement>().SendAsync(stoppingToken);
                    return;
                }

                logger.LogInformation("QR Kodum duyurusu yeni işletme panelinin yayına alınmasını bekliyor.");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "QR Kodum duyurusu çalıştırılamadı. Daha sonra tekrar kontrol edilecek.");
            }

            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        }
    }
}
