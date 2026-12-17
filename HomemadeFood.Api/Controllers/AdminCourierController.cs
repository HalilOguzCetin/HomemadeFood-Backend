using System.ComponentModel.DataAnnotations;
using HomemadeFood.Api.Constants;
using HomemadeFood.Api.DTOs.Courier;
using HomemadeFood.Api.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomemadeFood.Api.Controllers;

[ApiController]
[Route("api/Admin/couriers")]
[Authorize(Roles = UserRoles.Admin)]
[NonController]
public sealed class AdminCourierController(ICourierService service) : CourierApiControllerBase
{
    [HttpGet]
    public Task<IActionResult> List([FromQuery, Range(1, 10000)] int page = 1, CancellationToken ct = default)
        => ExecuteAsync(_ => service.ListAsync(page, ct));
    [HttpPost]
    public Task<IActionResult> Create(CreateCourierRequest request, CancellationToken ct)
        => ExecuteAsync(admin => service.CreateAsync(request, admin, ct));
    [HttpPut("{id:int:min(1)}/approval")]
    public Task<IActionResult> Review(int id, ReviewCourierRequest request, CancellationToken ct)
        => ExecuteAsync(admin => service.ReviewAsync(id, request, admin, ct));
}
