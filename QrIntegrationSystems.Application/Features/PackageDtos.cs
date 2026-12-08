using System.ComponentModel.DataAnnotations;

namespace QrIntegrationSystems.Application.Features
{
    public class PackageConfigOptionDto
    {
        public string Value { get; set; } = "";
        public string Label { get; set; } = "";
    }

    public class PackageConfigFieldDto
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        // "secret" | "text" | "select" | "url" | "number"
        public string Type { get; set; } = "text";
        public bool Required { get; set; }
        public string? Placeholder { get; set; }
        public string? HelpText { get; set; }
        public string? DefaultValue { get; set; }
        public List<PackageConfigOptionDto>? Options { get; set; }
    }

    public class PackageDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = null!;
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public List<string> Features { get; set; } = new();
        public List<PackageConfigFieldDto> ConfigSchema { get; set; } = new();
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class BusinessPackageDto
    {
        public int Id { get; set; }
        public int PackageId { get; set; }
        public string Code { get; set; } = null!;
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public List<string> Features { get; set; } = new();
        public bool IsActive { get; set; }
        // İşletmenin aktif aboneliği (EndDate > UtcNow) ve paket aktifliği birlikte değerlendirilir.
        public bool IsEffective { get; set; }
        public DateTime AssignedAt { get; set; }
        // Paketin geçerliliği işletmenin ana aboneliğine bağlıdır (ayrı bitiş tarihi yoktur).
        public DateTime? SubscriptionEndDate { get; set; }
        // Gizli olmayan ayarlar (örn: { "groqModel": "openai/gpt-oss-20b" })
        public Dictionary<string, string> Config { get; set; } = new();
        // Gizli alanlar asla düz metin dönmez; yalnızca maskeli ipucu döner (örn: { "groqApiKey": "gsk_…6LpK" })
        public Dictionary<string, string> SecretHints { get; set; } = new();
    }

    public class BusinessPackageSelectionDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir paket seçin.")]
        public int PackageId { get; set; }
        public Dictionary<string, string>? Config { get; set; }
    }

    public class SyncBusinessPackagesDto
    {
        [Required]
        public List<BusinessPackageSelectionDto> Packages { get; set; } = new();
    }
}
