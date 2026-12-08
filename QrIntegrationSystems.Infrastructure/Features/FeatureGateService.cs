using Microsoft.EntityFrameworkCore;
using QrIntegrationSystems.Application.Features;
using QrIntegrationSystems.Infrastructure.Data;

namespace QrIntegrationSystems.Infrastructure.Features
{
    public sealed class FeatureGateService : IFeatureGateService
    {
        private readonly AppDbContext _db;

        public FeatureGateService(AppDbContext db)
        {
            _db = db;
        }

        public async Task<List<string>> GetActiveFeaturesAsync(int businessId, CancellationToken ct = default)
        {
            if (businessId <= 0)
            {
                return new List<string>();
            }

            var utcNow = DateTime.UtcNow;

            // Paket geçerliliği doğrudan işletmenin aktif aboneliğine bağlıdır.
            bool hasActiveSubscription = await _db.Subscriptions
                .AsNoTracking()
                .AnyAsync(s => s.BusinessId == businessId
                            && s.IsDeleted == false
                            && s.EndDate > utcNow, ct);

            if (hasActiveSubscription == false)
            {
                return new List<string>();
            }

            var packages = await _db.BusinessPackages
                .AsNoTracking()
                .Where(bp => bp.BusinessId == businessId
                          && bp.IsActive == true
                          && bp.Package.IsActive == true)
                .Select(bp => bp.Package)
                .ToListAsync(ct);

            return packages
                .SelectMany(p => p.GetFeatureList())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public async Task<bool> HasFeatureAsync(int businessId, string featureCode, CancellationToken ct = default)
        {
            if (businessId <= 0 || string.IsNullOrWhiteSpace(featureCode) == true)
            {
                return false;
            }

            string target = featureCode.Trim();
            var activeFeatures = await GetActiveFeaturesAsync(businessId, ct);
            return activeFeatures.Any(code => code.Equals(target, StringComparison.OrdinalIgnoreCase));
        }
    }
}
