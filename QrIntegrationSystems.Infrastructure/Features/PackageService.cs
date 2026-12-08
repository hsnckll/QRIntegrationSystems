using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QrIntegrationSystems.Application.Features;
using QrIntegrationSystems.Domain.Entities;
using QrIntegrationSystems.Infrastructure.Data;

namespace QrIntegrationSystems.Infrastructure.Features
{
    public sealed class PackageService : IPackageService
    {
        private readonly AppDbContext _db;
        private readonly PackageConfigProtector _protector;

        public PackageService(AppDbContext db, PackageConfigProtector protector)
        {
            _db = db;
            _protector = protector;
        }

        public async Task<List<PackageDto>> GetAllActiveAsync(CancellationToken ct = default)
        {
            var items = await _db.Packages
                .AsNoTracking()
                .Where(p => p.IsActive == true)
                .OrderBy(p => p.Id)
                .ToListAsync(ct);

            return items.Select(p => new PackageDto
            {
                Id = p.Id,
                Code = p.Code,
                Name = p.Name,
                Description = p.Description,
                Features = p.GetFeatureList(),
                ConfigSchema = PackageConfigProtector.ParseSchema(p.ConfigSchemaJson),
                IsActive = p.IsActive,
                CreatedAt = p.CreatedAt
            }).ToList();
        }

        public async Task<List<BusinessPackageDto>> GetBusinessPackagesAsync(int businessId, CancellationToken ct = default)
        {
            bool businessExists = await _db.Businesses
                .AsNoTracking()
                .AnyAsync(b => b.Id == businessId && b.IsDeleted == false, ct);

            if (businessExists == false)
            {
                throw new ValidationException("İşletme bulunamadı.");
            }

            var utcNow = DateTime.UtcNow;

            DateTime? activeSubEnd = await _db.Subscriptions
                .AsNoTracking()
                .Where(s => s.BusinessId == businessId && s.IsDeleted == false && s.EndDate > utcNow)
                .OrderByDescending(s => s.EndDate)
                .Select(s => (DateTime?)s.EndDate)
                .FirstOrDefaultAsync(ct);

            var rows = await _db.BusinessPackages
                .AsNoTracking()
                .Include(bp => bp.Package)
                .Where(bp => bp.BusinessId == businessId && bp.IsActive == true)
                .OrderBy(bp => bp.PackageId)
                .ToListAsync(ct);

            return rows.Select(bp => MapBusinessPackage(bp, activeSubEnd, _protector)).ToList();
        }

        public async Task<List<BusinessPackageDto>> SyncBusinessPackagesAsync(
            int businessId,
            SyncBusinessPackagesDto dto,
            CancellationToken ct = default)
        {
            bool businessExists = await _db.Businesses
                .AsNoTracking()
                .AnyAsync(b => b.Id == businessId && b.IsDeleted == false, ct);

            if (businessExists == false)
            {
                throw new ValidationException("İşletme bulunamadı.");
            }

            var requestedList = dto.Packages ?? new List<BusinessPackageSelectionDto>();
            var duplicateIds = requestedList
                .GroupBy(x => x.PackageId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicateIds.Count > 0)
            {
                throw new ValidationException("Aynı paket bir işletmeye birden fazla kez seçilemez.");
            }

            var requestedById = requestedList.ToDictionary(x => x.PackageId, x => x.Config);
            var requestedIds = requestedById.Keys.ToList();

            var catalogById = new Dictionary<int, Package>();
            if (requestedIds.Count > 0)
            {
                var activeCatalog = await _db.Packages
                    .AsNoTracking()
                    .Where(p => requestedIds.Contains(p.Id) && p.IsActive == true)
                    .ToListAsync(ct);

                if (activeCatalog.Count != requestedIds.Count)
                {
                    throw new ValidationException("Seçilen paketlerden biri bulunamadı veya pasif durumda.");
                }

                catalogById = activeCatalog.ToDictionary(p => p.Id);
            }

            var existingRows = await _db.BusinessPackages
                .Where(bp => bp.BusinessId == businessId)
                .ToListAsync(ct);

            var existingByPackageId = existingRows.ToDictionary(r => r.PackageId);

            // Önce tüm seçili paketlerin dinamik alanlarını doğrula ve şifrele
            var validatedConfigs = new Dictionary<int, string?>();
            foreach (var kvp in requestedById)
            {
                var pkg = catalogById[kvp.Key];
                existingByPackageId.TryGetValue(kvp.Key, out var existingRow);
                validatedConfigs[kvp.Key] = BuildValidatedConfigJson(pkg, kvp.Value, existingRow?.ConfigJson, _protector);
            }

            var utcNow = DateTime.UtcNow;

            foreach (var row in existingRows)
            {
                if (validatedConfigs.TryGetValue(row.PackageId, out string? nextConfigJson) == true)
                {
                    if (row.IsActive == false)
                    {
                        row.IsActive = true;
                        row.AssignedAt = utcNow;
                    }

                    if (row.ConfigJson != nextConfigJson)
                    {
                        row.ConfigJson = nextConfigJson;
                    }
                }
                else if (row.IsActive == true)
                {
                    row.IsActive = false;
                }
            }

            foreach (var kvp in validatedConfigs)
            {
                if (existingByPackageId.ContainsKey(kvp.Key) == false)
                {
                    await _db.BusinessPackages.AddAsync(new BusinessPackage
                    {
                        BusinessId = businessId,
                        PackageId = kvp.Key,
                        IsActive = true,
                        AssignedAt = utcNow,
                        ConfigJson = kvp.Value
                    }, ct);
                }
            }

            await _db.SaveChangesAsync(ct);
            return await GetBusinessPackagesAsync(businessId, ct);
        }

        public static string? BuildValidatedConfigJson(
            Package pkg,
            Dictionary<string, string>? submitted,
            string? existingConfigJson,
            PackageConfigProtector protector)
        {
            var schema = PackageConfigProtector.ParseSchema(pkg.ConfigSchemaJson);
            if (schema.Count == 0)
            {
                return null;
            }

            var existingRaw = PackageConfigProtector.ParseRawConfig(existingConfigJson);
            var incoming = submitted == null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(submitted, StringComparer.OrdinalIgnoreCase);

            var finalDict = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var field in schema)
            {
                if (string.IsNullOrWhiteSpace(field.Key) == true)
                {
                    continue;
                }

                incoming.TryGetValue(field.Key, out string? rawSubmitted);
                string trimmed = (rawSubmitted ?? "").Trim();
                bool isSecret = string.Equals(field.Type, "secret", StringComparison.OrdinalIgnoreCase);

                if (isSecret == true)
                {
                    if (string.IsNullOrWhiteSpace(trimmed) == false)
                    {
                        if (trimmed.Length > 500)
                        {
                            throw new ValidationException($"{pkg.Name}: '{field.Label}' en fazla 500 karakter olabilir.");
                        }
                        finalDict[field.Key] = protector.Protect(trimmed);
                    }
                    else if (existingRaw.TryGetValue(field.Key, out string? existingEncrypted) == true
                             && string.IsNullOrWhiteSpace(existingEncrypted) == false)
                    {
                        // Mevcut gizli anahtarı koru (ör. yalnızca model değiştirilirken)
                        finalDict[field.Key] = existingEncrypted;
                    }
                    else if (field.Required == true)
                    {
                        throw new ValidationException($"{pkg.Name} için '{field.Label}' alanı zorunludur.");
                    }
                    continue;
                }

                string effectiveValue = string.IsNullOrWhiteSpace(trimmed) == false
                    ? trimmed
                    : (string.IsNullOrWhiteSpace(field.DefaultValue) == false ? field.DefaultValue.Trim() : "");

                if (string.IsNullOrWhiteSpace(effectiveValue) == true)
                {
                    if (field.Required == true)
                    {
                        throw new ValidationException($"{pkg.Name} için '{field.Label}' alanı zorunludur.");
                    }
                    continue;
                }

                if (effectiveValue.Length > 500)
                {
                    throw new ValidationException($"{pkg.Name}: '{field.Label}' en fazla 500 karakter olabilir.");
                }

                if (string.Equals(field.Type, "select", StringComparison.OrdinalIgnoreCase) == true
                    && field.Options != null
                    && field.Options.Count > 0)
                {
                    bool allowed = field.Options.Any(o => string.Equals(o.Value, effectiveValue, StringComparison.OrdinalIgnoreCase));
                    if (allowed == false)
                    {
                        throw new ValidationException($"{pkg.Name}: '{field.Label}' için geçersiz seçim yapıldı.");
                    }
                }

                if (string.Equals(field.Type, "url", StringComparison.OrdinalIgnoreCase) == true)
                {
                    bool validUrl = Uri.TryCreate(effectiveValue, UriKind.Absolute, out var uri)
                        && (uri.Scheme == "https" || uri.Scheme == "http");
                    if (validUrl == false)
                    {
                        throw new ValidationException($"{pkg.Name}: '{field.Label}' geçerli bir HTTP(S) adresi olmalıdır.");
                    }
                }

                finalDict[field.Key] = effectiveValue;
            }

            if (finalDict.Count == 0)
            {
                return null;
            }

            return JsonSerializer.Serialize(finalDict);
        }

        public static BusinessPackageDto MapBusinessPackage(
            BusinessPackage bp,
            DateTime? activeSubscriptionEndDate,
            PackageConfigProtector protector)
        {
            bool hasActiveSub = activeSubscriptionEndDate.HasValue;
            bool effective = bp.IsActive == true
                && hasActiveSub == true
                && bp.Package != null
                && bp.Package.IsActive == true;

            var publicConfig = new Dictionary<string, string>(StringComparer.Ordinal);
            var secretHints = new Dictionary<string, string>(StringComparer.Ordinal);

            if (bp.Package != null)
            {
                var schema = PackageConfigProtector.ParseSchema(bp.Package.ConfigSchemaJson);
                var raw = PackageConfigProtector.ParseRawConfig(bp.ConfigJson);

                foreach (var field in schema)
                {
                    bool isSecret = string.Equals(field.Type, "secret", StringComparison.OrdinalIgnoreCase);
                    if (raw.TryGetValue(field.Key, out string? storedVal) == true && string.IsNullOrWhiteSpace(storedVal) == false)
                    {
                        if (isSecret == true)
                        {
                            string plain = protector.Unprotect(storedVal);
                            secretHints[field.Key] = string.IsNullOrWhiteSpace(plain) == false
                                ? PackageConfigProtector.MaskSecret(plain)
                                : "Kayıtlı";
                        }
                        else
                        {
                            publicConfig[field.Key] = storedVal;
                        }
                    }
                    else if (isSecret == false && string.IsNullOrWhiteSpace(field.DefaultValue) == false)
                    {
                        publicConfig[field.Key] = field.DefaultValue;
                    }
                }
            }

            return new BusinessPackageDto
            {
                Id = bp.Id,
                PackageId = bp.PackageId,
                Code = bp.Package?.Code ?? "",
                Name = bp.Package?.Name ?? "",
                Description = bp.Package?.Description,
                Features = bp.Package == null ? new List<string>() : bp.Package.GetFeatureList(),
                IsActive = bp.IsActive,
                IsEffective = effective,
                AssignedAt = bp.AssignedAt,
                SubscriptionEndDate = activeSubscriptionEndDate,
                Config = publicConfig,
                SecretHints = secretHints
            };
        }
    }
}
