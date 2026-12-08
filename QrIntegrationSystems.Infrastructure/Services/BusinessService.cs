using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QrIntegrationSystems.Application.DTOs.Business;
using QrIntegrationSystems.Application.DTOs.QRCode;
using QrIntegrationSystems.Application.DTOs.Subscription;
using QrIntegrationSystems.Application.DTOs.Template;
using QrIntegrationSystems.Application.Features;
using QrIntegrationSystems.Application.Interfaces;
using QrIntegrationSystems.Domain.Entities;
using QrIntegrationSystems.Infrastructure.Configuration;
using QrIntegrationSystems.Infrastructure.Data;
using QrIntegrationSystems.Infrastructure.Features;

namespace QrIntegrationSystems.Infrastructure.Services
{
    public class BusinessService : IBusinessService
    {
        private readonly AppDbContext _db;
        private readonly TemplatePackageStore _packages;
        private readonly AuthSessionStore _sessions;
        private readonly PackageConfigProtector _configProtector;

        public BusinessService(
            AppDbContext db,
            TemplatePackageStore packages,
            AuthSessionStore sessions,
            PackageConfigProtector? configProtector = null)
        {
            _db = db;
            _packages = packages;
            _sessions = sessions;
            _configProtector = configProtector ?? new PackageConfigProtector(Options.Create(new JwtOptions()));
        }

        // ─────────────────────────────────────────
        // 1. TÜM İŞLETMELERİ LİSTELE (SuperAdmin için özet liste)
        // ─────────────────────────────────────────
        public async Task<List<BusinessListDto>> GetAllAsync()
        {
            return await _db.Businesses
                .Where(b => b.IsDeleted == false)
                .OrderByDescending(b => b.CreatedAt)
                .Select(b => new BusinessListDto
                {
                    Id = b.Id,
                    Name = b.Name,
                    Slug = b.Slug,
                    Email = b.Email,
                    OwnerName = b.OwnerName,
                    Phone = b.Phone,
                    IsActive = b.IsActive,
                    CreatedAt = b.CreatedAt
                })
                .ToListAsync();
        }

        // ─────────────────────────────────────────
        // 2. TEK İŞLETME DETAYI (Template, Aktif QR ve Abonelik ile)
        // ─────────────────────────────────────────
        public async Task<BusinessDetailDto> GetByIdAsync(int id)
        {
            var business = await _db.Businesses
                .Include(b => b.Template)
                .Include(b => b.QRCodes)
                .Include(b => b.Subscriptions)
                .Include(b => b.BusinessPackages)
                    .ThenInclude(bp => bp.Package)
                .FirstOrDefaultAsync(b => b.Id == id && b.IsDeleted == false);

            if (business == null)
                throw new ValidationException("İşletme bulunamadı.");

            return MapToDetailDto(business);
        }

        public async Task<List<BusinessDetailDto>> GetAllDetailsAsync()
        {
            var list = await _db.Businesses.AsNoTracking().Where(b => b.IsDeleted == false)
                .Include(b => b.Template)
                .Include(b => b.QRCodes)
                .Include(b => b.Subscriptions)
                .Include(b => b.BusinessPackages)
                    .ThenInclude(bp => bp.Package)
                .AsSplitQuery()
                .OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id).ToListAsync();
            return list.Select(MapToDetailDto).ToList();
        }

        // ─────────────────────────────────────────
        // 3. YENİ İŞLETME OLUŞTUR (Slug'ı siz belirlersiniz)
        // ─────────────────────────────────────────
        public async Task<BusinessDetailDto> CreateAsync(CreateBusinessDto dto)
        {
            // Slug temizleme (küçük harfe çevir ve boşlukları temizle)
            string cleanSlug = dto.Slug.Trim().ToLower();

            // Slug daha önce alınmış mı kontrolü
            bool slugExists = await _db.Businesses
                .AnyAsync(b => b.Slug == cleanSlug && b.IsDeleted == false);

            if (slugExists == true)
                throw new ValidationException("Bu slug (subdomain) zaten kullanılıyor. Lütfen başka bir slug belirleyin.");

            // Email kontrolü
            bool emailExists = await _db.Businesses
                .AnyAsync(b => b.Email.ToLower() == dto.Email.Trim().ToLower() && b.IsDeleted == false);

            if (emailExists == true)
                throw new ValidationException("Bu e-posta adresi zaten kayıtlı.");

            // Template kontrolü
            if (dto.TemplateId.HasValue)
            {
                var selectedTemplate = await _db.Templates.FindAsync(dto.TemplateId.Value);
                if (selectedTemplate == null)
                    throw new ValidationException("Seçilen şablon bulunamadı.");
                if (_packages.IsAvailable(selectedTemplate.FolderName) == false)
                    throw new ValidationException("Seçilen şablon bulunamadı veya paket dosyaları eksik.");
            }

            // Seçilen ek paketlerin ve dinamik ayarların ön doğrulaması (hatalı veri varsa işletme oluşturulmaz)
            var requestedSelections = new List<BusinessPackageSelectionDto>();
            if (dto.Packages != null && dto.Packages.Count > 0)
            {
                requestedSelections = dto.Packages.Where(p => p.PackageId > 0).ToList();
            }
            else if (dto.PackageIds != null && dto.PackageIds.Count > 0)
            {
                requestedSelections = dto.PackageIds
                    .Where(pid => pid > 0)
                    .Distinct()
                    .Select(pid => new BusinessPackageSelectionDto { PackageId = pid })
                    .ToList();
            }

            var duplicatePkgIds = requestedSelections
                .GroupBy(x => x.PackageId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicatePkgIds.Count > 0)
                throw new ValidationException("Aynı paket bir işletmeye birden fazla kez seçilemez.");

            var validatedPackageConfigs = new Dictionary<int, string?>();
            if (requestedSelections.Count > 0)
            {
                var requestedIds = requestedSelections.Select(s => s.PackageId).ToList();
                var catalog = await _db.Packages
                    .AsNoTracking()
                    .Where(p => requestedIds.Contains(p.Id) && p.IsActive == true)
                    .ToListAsync();

                if (catalog.Count != requestedIds.Count)
                    throw new ValidationException("Seçilen ek paketlerden biri bulunamadı veya pasif durumda.");

                var catalogById = catalog.ToDictionary(p => p.Id);
                foreach (var sel in requestedSelections)
                {
                    validatedPackageConfigs[sel.PackageId] = PackageService.BuildValidatedConfigJson(
                        catalogById[sel.PackageId],
                        sel.Config,
                        existingConfigJson: null,
                        _configProtector);
                }
            }

            var newBusiness = new Business
            {
                Name = dto.Name,
                Slug = cleanSlug, // Sizin belirlediğiniz slug
                Email = dto.Email.Trim().ToLowerInvariant(),
                OwnerName = dto.OwnerName,
                Phone = dto.Phone,
                Address = dto.Address,
                TemplateId = dto.TemplateId,
                IsActive = true,
                IsDeleted = false,
                CreatedAt = DateTime.UtcNow
            };

            await _db.Businesses.AddAsync(newBusiness);
            await _db.SaveChangesAsync();

            // ─────────────────────────────────────────
            // Otomatik Başlangıç Aboneliği Oluştur
            // ─────────────────────────────────────────
            var subStart = dto.SubscriptionStartDate ?? DateTime.UtcNow;
            DateTime subEnd;
            if (dto.SubscriptionEndDate.HasValue == true)
            {
                subEnd = dto.SubscriptionEndDate.Value;
            }
            else
            {
                int months = (dto.SubscriptionMonths.HasValue == true && dto.SubscriptionMonths.Value > 0)
                    ? dto.SubscriptionMonths.Value
                    : 3; // Varsayılan 3 ay başlangıç paketi
                subEnd = subStart.AddMonths(months);
            }

            var initialSubscription = new Subscription
            {
                BusinessId = newBusiness.Id,
                StartDate = subStart,
                EndDate = subEnd,
                AmountPaid = dto.SubscriptionAmountPaid ?? 0,
                PaymentMethod = string.IsNullOrWhiteSpace(dto.SubscriptionPaymentMethod) == false
                    ? dto.SubscriptionPaymentMethod
                    : "Ücretsiz / Deneme",
                Note = string.IsNullOrWhiteSpace(dto.SubscriptionNote) == false
                    ? dto.SubscriptionNote
                    : "İşletme başlangıç paketi",
                CreatedAt = DateTime.UtcNow,
                IsDeleted = false
            };

            await _db.Subscriptions.AddAsync(initialSubscription);

            if (validatedPackageConfigs.Count > 0)
            {
                var assignedAt = DateTime.UtcNow;
                foreach (var kvp in validatedPackageConfigs)
                {
                    await _db.BusinessPackages.AddAsync(new BusinessPackage
                    {
                        BusinessId = newBusiness.Id,
                        PackageId = kvp.Key,
                        IsActive = true,
                        AssignedAt = assignedAt,
                        ConfigJson = kvp.Value
                    });
                }
            }

            await _db.SaveChangesAsync();

            return await GetByIdAsync(newBusiness.Id);
        }

        // ─────────────────────────────────────────
        // 4. İŞLETME BİLGİLERİNİ GÜNCELLE
        // ─────────────────────────────────────────
        public async Task<BusinessDetailDto> UpdateAsync(int id, UpdateBusinessDto dto)
        {
            var business = await _db.Businesses
                .FirstOrDefaultAsync(b => b.Id == id && b.IsDeleted == false);

            if (business == null)
                throw new ValidationException("İşletme bulunamadı.");

            var oldEmail = business.Email.Trim().ToLowerInvariant();
            var nextEmail = dto.Email == null ? oldEmail : dto.Email.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(nextEmail) || nextEmail.Length > 254 || !new EmailAddressAttribute().IsValid(nextEmail))
                throw new ValidationException("Geçerli bir e-posta adresi girin.");
            var emailChanged = oldEmail != nextEmail;
            if (emailChanged)
            {
                if (await _db.Businesses.AnyAsync(b => b.Id != id && !b.IsDeleted && b.Email.ToLower() == nextEmail))
                    throw new ValidationException("Bu e-posta adresi başka bir işletme tarafından kullanılıyor.");
                if (await _db.SuperAdmins.AnyAsync(a => a.Email.ToLower() == nextEmail))
                    throw new ValidationException("Yönetici e-postası işletme e-postası olarak kullanılamaz.");
            }

            // Template kontrolü (yalnızca şablon gerçekten değiştirildiyse paket dosyaları kontrol edilir)
            bool templateChanged = dto.TemplateId != business.TemplateId;
            if (dto.TemplateId.HasValue && templateChanged == true)
            {
                var selectedTemplate = await _db.Templates.FindAsync(dto.TemplateId.Value);
                if (selectedTemplate == null)
                    throw new ValidationException("Seçilen şablon bulunamadı.");
                if (_packages.IsAvailable(selectedTemplate.FolderName) == false)
                    throw new ValidationException("Seçilen şablon bulunamadı veya paket dosyaları eksik.");
            }

            business.Name = dto.Name;
            business.Email = nextEmail;
            business.OwnerName = dto.OwnerName;
            business.Phone = dto.Phone;
            business.Address = dto.Address;
            business.TemplateId = dto.TemplateId;
            business.UpdatedAt = DateTime.UtcNow;

            if (emailChanged)
            {
                var pendingCodes = await _db.OTPCodes.Where(o => !o.IsUsed &&
                    (o.Email.ToLower() == oldEmail || o.Email.ToLower() == nextEmail)).ToListAsync();
                foreach (var code in pendingCodes) code.IsUsed = true;
            }
            await _db.SaveChangesAsync();
            if (emailChanged) _sessions.RevokeBusiness(id);

            return await GetByIdAsync(id);
        }

        // ─────────────────────────────────────────
        // 5. İŞLETMEYİ SİL (Soft Delete)
        // ─────────────────────────────────────────
        public async Task DeleteAsync(int id)
        {
            var business = await _db.Businesses
                .FirstOrDefaultAsync(b => b.Id == id && b.IsDeleted == false);

            if (business == null)
                throw new ValidationException("Silinecek işletme bulunamadı.");

            _sessions.RevokeBusiness(id);
            business.IsDeleted = true;
            business.DeletedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
        }

        // ─────────────────────────────────────────
        // 6. AKTİF / PASİF DURUMUNU TERSİNE ÇEVİR
        // ─────────────────────────────────────────
        public async Task ToggleActiveAsync(int id)
        {
            var business = await _db.Businesses
                .FirstOrDefaultAsync(b => b.Id == id && b.IsDeleted == false);

            if (business == null)
                throw new ValidationException("İşletme bulunamadı.");

            _sessions.RevokeBusiness(id);
            business.IsActive = (business.IsActive == false);
            business.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
        }

        // ─────────────────────────────────────────
        // 7. LOGO YOLUNU GÜNCELLE
        // ─────────────────────────────────────────
        public async Task UpdateLogoAsync(int id, string logoPath)
        {
            var business = await _db.Businesses
                .FirstOrDefaultAsync(b => b.Id == id && b.IsDeleted == false);

            if (business == null)
                throw new ValidationException("İşletme bulunamadı.");

            business.LogoPath = logoPath;
            business.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
        }

        // ─────────────────────────────────────────
        // 8. BANNER YOLUNU GÜNCELLE
        // ─────────────────────────────────────────
        public async Task UpdateBannerAsync(int id, string bannerPath)
        {
            var business = await _db.Businesses
                .FirstOrDefaultAsync(b => b.Id == id && b.IsDeleted == false);

            if (business == null)
                throw new ValidationException("İşletme bulunamadı.");

            business.BannerPath = bannerPath;
            business.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
        }

        // ─────────────────────────────────────────
        // 9. İŞLETMENİN KENDİ QR TARAMA İSTATİSTİKLERİ
        // ─────────────────────────────────────────
        public async Task<BusinessStatisticsDto> GetStatisticsAsync(int businessId)
        {
            var now = DateTime.UtcNow;
            var todayStart = new DateTime(now.Year, now.Month, now.Day, 0, 0, 0, DateTimeKind.Utc);
            var thisMonthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

            var scans = await _db.QRScans
                .AsNoTracking()
                .Where(s => s.BusinessId == businessId)
                .OrderByDescending(s => s.ScannedAt)
                .Select(s => s.ScannedAt)
                .ToListAsync();

            return new BusinessStatisticsDto
            {
                TotalScans = scans.Count,
                TodayScans = scans.Count(s => s >= todayStart),
                ThisMonthScans = scans.Count(s => s >= thisMonthStart),
                Scans = scans
            };
        }

        // ─────────────────────────────────────────
        // YARDIMCI METOT: Detay DTO Dönüşümü
        // ─────────────────────────────────────────
        private BusinessDetailDto MapToDetailDto(Business b)
        {
            var activeQr = b.QRCodes
                .Where(q => q.IsActive == true && q.IsDeleted == false)
                .OrderByDescending(q => q.CreatedAt)
                .FirstOrDefault();

            var activeSub = b.Subscriptions
                .Where(s => s.IsDeleted == false && s.EndDate > DateTime.UtcNow)
                .OrderByDescending(s => s.EndDate)
                .FirstOrDefault();

            DateTime? activeSubEnd = activeSub == null ? null : activeSub.EndDate;
            var activePackages = b.BusinessPackages
                .Where(bp => bp.IsActive == true)
                .OrderBy(bp => bp.PackageId)
                .Select(bp => PackageService.MapBusinessPackage(bp, activeSubEnd, _configProtector))
                .ToList();

            var activeFeatures = activePackages
                .Where(p => p.IsEffective == true)
                .SelectMany(p => p.Features)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new BusinessDetailDto
            {
                Id = b.Id,
                Name = b.Name,
                Slug = b.Slug,
                Email = b.Email,
                OwnerName = b.OwnerName,
                Phone = b.Phone,
                Address = b.Address,
                LogoPath = b.LogoPath,
                BannerPath = b.BannerPath,
                IsActive = b.IsActive,
                CreatedAt = b.CreatedAt,
                UpdatedAt = b.UpdatedAt,
                Template = b.Template == null ? null : new TemplateResponseDto
                {
                    Id = b.Template.Id,
                    Name = b.Template.Name,
                    FolderName = b.Template.FolderName,
                    ThumbnailPath = b.Template.ThumbnailPath
                },
                ActiveQRCode = activeQr == null ? null : new QRCodeResponseDto
                {
                    Id = activeQr.Id,
                    QRImagePath = activeQr.QRImagePath,
                    TargetUrl = activeQr.TargetUrl,
                    IsActive = activeQr.IsActive,
                    CreatedAt = activeQr.CreatedAt
                },
                ActiveSubscription = activeSub == null ? null : new SubscriptionResponseDto
                {
                    Id = activeSub.Id,
                    StartDate = activeSub.StartDate,
                    EndDate = activeSub.EndDate,
                    AmountPaid = activeSub.AmountPaid,
                    PaymentMethod = activeSub.PaymentMethod,
                    Note = activeSub.Note,
                    CreatedAt = activeSub.CreatedAt
                },
                LatestSubscription = b.Subscriptions.Where(s => s.IsDeleted == false).OrderByDescending(s => s.EndDate)
                    .Select(s => new SubscriptionResponseDto { Id = s.Id, StartDate = s.StartDate, EndDate = s.EndDate, AmountPaid = s.AmountPaid, PaymentMethod = s.PaymentMethod, Note = s.Note, CreatedAt = s.CreatedAt }).FirstOrDefault(),
                Packages = activePackages,
                ActiveFeatures = activeFeatures
            };
        }
    }
}
