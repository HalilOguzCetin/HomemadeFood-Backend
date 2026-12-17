using System.ComponentModel.DataAnnotations;
using HomemadeFood.Api.Constants;
using HomemadeFood.Api.DTOs.Courier;
using HomemadeFood.Api.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomemadeFood.Api.Controllers;

[ApiController]
[Route("api/Admin")]
[Authorize(Roles = UserRoles.Admin)]
[NonController]
public sealed class AdminDeliveryOperationsController(IDeliveryOperationsService service) : CourierApiControllerBase
{
    [HttpGet("delivery-providers")]
    public Task<IActionResult> Providers([FromQuery, Range(1, 10000)] int page = 1, CancellationToken ct = default)
        => ExecuteAsync(_ => service.ProvidersAsync(page, ct));
    [HttpPost("delivery-providers")]
    public Task<IActionResult> CreateProvider(SaveDeliveryProviderRequest request, CancellationToken ct)
        => ExecuteAsync(_ => service.CreateProviderAsync(request, ct));
    [HttpPut("delivery-providers/{id:int:min(1)}")]
    public Task<IActionResult> UpdateProvider(int id, UpdateDeliveryProviderRequest request, CancellationToken ct)
        => ExecuteAsync(_ => service.UpdateProviderAsync(id, request, ct));
    [HttpGet("service-areas")]
    public Task<IActionResult> Areas([FromQuery, Range(1, 10000)] int page = 1, CancellationToken ct = default)
        => ExecuteAsync(_ => service.AreasAsync(page, ct));
    [HttpPost("service-areas")]
    public Task<IActionResult> CreateArea(SaveServiceAreaRequest request, CancellationToken ct)
        => ExecuteAsync(_ => service.CreateAreaAsync(request, ct));
    [HttpPut("service-areas/{id:int:min(1)}")]
    public Task<IActionResult> UpdateArea(int id, UpdateServiceAreaRequest request, CancellationToken ct)
        => ExecuteAsync(_ => service.UpdateAreaAsync(id, request, ct));
    [HttpGet("delivery-providers/{providerId:int:min(1)}/service-areas")]
    public Task<IActionResult> Coverage(int providerId, [FromQuery, Range(1, 10000)] int page = 1, CancellationToken ct = default)
        => ExecuteAsync(_ => service.CoverageAsync(providerId, page, ct));
    [HttpPut("delivery-providers/{providerId:int:min(1)}/service-areas/{areaId:int:min(1)}")]
    public Task<IActionResult> SetCoverage(int providerId, int areaId, SetProviderCoverageRequest request, CancellationToken ct)
        => ExecuteAsync(_ => service.SetCoverageAsync(providerId, areaId, request, ct));
    [HttpPost("deliveries")]
    public Task<IActionResult> CreateDelivery(CreateDeliveryRequest request, CancellationToken ct)
        => ExecuteAsync(admin => service.CreateDeliveryAsync(request, admin, ct));
}
