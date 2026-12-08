namespace QrIntegrationSystems.Domain.Entities
{
    public class BusinessPackage
    {
        public int Id { get; set; }
        public int BusinessId { get; set; }
        public int PackageId { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime AssignedAt { get; set; } = DateTime.UtcNow;

        // İşletmeye özel paket ayarları (JSON sözlük; "secret" tipindeki değerler AES-256-GCM ile şifreli saklanır).
        // Paket geçerlilik süresi işletmenin aktif aboneliğine (Subscriptions.EndDate) bağlıdır.
        public string? ConfigJson { get; set; }

        public Business Business { get; set; } = null!;
        public Package Package { get; set; } = null!;
    }
}
