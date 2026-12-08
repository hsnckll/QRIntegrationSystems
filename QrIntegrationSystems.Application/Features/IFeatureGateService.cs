namespace QrIntegrationSystems.Application.Features
{
    public interface IFeatureGateService
    {
        Task<List<string>> GetActiveFeaturesAsync(int businessId, CancellationToken ct = default);
        Task<bool> HasFeatureAsync(int businessId, string featureCode, CancellationToken ct = default);
    }
}
