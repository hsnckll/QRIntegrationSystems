namespace QrIntegrationSystems.Domain.Entities
{
    public class Package
    {
        public int Id { get; set; }
        public string Code { get; set; } = null!;
        public string Name { get; set; } = null!;
        public string? Description { get; set; }

        // Virgülle ayrılmış özellik kodları (örn: "chatbot" veya "chatbot,multi_language")
        public string Features { get; set; } = string.Empty;

        // Yönetim panelinde paket seçildiğinde otomatik çizilecek dinamik alan şeması (JSON dizi)
        public string? ConfigSchemaJson { get; set; }

        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        public ICollection<BusinessPackage> BusinessPackages { get; set; } = new List<BusinessPackage>();

        public List<string> GetFeatureList()
        {
            if (string.IsNullOrWhiteSpace(Features) == true)
            {
                return new List<string>();
            }

            return Features
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(f => f.ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public bool HasFeature(string featureCode)
        {
            if (string.IsNullOrWhiteSpace(featureCode) == true || string.IsNullOrWhiteSpace(Features) == true)
            {
                return false;
            }

            string target = featureCode.Trim();
            return GetFeatureList().Any(f => f.Equals(target, StringComparison.OrdinalIgnoreCase));
        }
    }
}
