using HomemadeFood.Api.Constants;
using System.ComponentModel.DataAnnotations;
using HomemadeFood.Api.DTOs.Courier;
using HomemadeFood.Api.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomemadeFood.Api.Controllers;

[ApiController]
[Route("api/Admin/deliveries")]
[Authorize(Roles = UserRoles.Admin)]
[NonController]
public sealed class AdminDeliveryAssignmentController(ICourierService service) : CourierApiControllerBase
{
    [HttpGet]
    public Task<IActionResult> List([FromQuery, Range(1, 10000)] int page = 1, CancellationToken ct = default)
        => ExecuteAsync(_ => service.ListDeliveriesAsync(page, ct));
    [HttpPost("{id:long:min(1)}/assignments")]
    public Task<IActionResult> Assign(long id, AssignCourierRequest request, CancellationToken ct)
        => ExecuteAsync(admin => service.AssignAsync(id, request, admin, ct));
}
