namespace QrIntegrationSystems.Application.Features
{
    public interface IPackageService
    {
        Task<List<PackageDto>> GetAllActiveAsync(CancellationToken ct = default);
        Task<List<BusinessPackageDto>> GetBusinessPackagesAsync(int businessId, CancellationToken ct = default);
        Task<List<BusinessPackageDto>> SyncBusinessPackagesAsync(int businessId, SyncBusinessPackagesDto dto, CancellationToken ct = default);
    }
}
