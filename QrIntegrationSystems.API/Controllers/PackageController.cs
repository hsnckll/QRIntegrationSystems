using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QrIntegrationSystems.Application.Features;

namespace QrIntegrationSystems.API.Controllers
{
    [Authorize(Roles = "SuperAdmin")]
    [ApiController]
    [Route("api/[controller]")]
    public sealed class PackageController : ControllerBase
    {
        private readonly IPackageService _packageService;

        public PackageController(IPackageService packageService)
        {
            _packageService = packageService;
        }

        // Tüm aktif paket / modül kataloğunu listeler (checkbox listesi için)
        [HttpGet]
        public async Task<IActionResult> GetAll(CancellationToken ct)
        {
            var packages = await _packageService.GetAllActiveAsync(ct);
            return Ok(packages);
        }

        // Bir işletmenin aktif tanımlı paketlerini listeler
        [HttpGet("business/{businessId:int}")]
        public async Task<IActionResult> GetByBusiness([FromRoute] int businessId, CancellationToken ct)
        {
            var items = await _packageService.GetBusinessPackagesAsync(businessId, ct);
            return Ok(items);
        }

        // Bir işletmenin paketlerini topluca günceller (yalnızca SuperAdmin)
        [HttpPut("business/{businessId:int}")]
        public async Task<IActionResult> SyncBusinessPackages(
            [FromRoute] int businessId,
            [FromBody] SyncBusinessPackagesDto dto,
            CancellationToken ct)
        {
            var updated = await _packageService.SyncBusinessPackagesAsync(businessId, dto, ct);
            return Ok(updated);
        }
    }
}
