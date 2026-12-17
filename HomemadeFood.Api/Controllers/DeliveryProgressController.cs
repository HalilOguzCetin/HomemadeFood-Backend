using HomemadeFood.Api.DTOs.Courier;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomemadeFood.Api.Controllers;

[ApiController, Authorize, Route("api/Delivery"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[NonController]
public sealed class DeliveryProgressController(DeliveryProgressService service) : CourierApiControllerBase
{
    [HttpPost("orders/{id:int:min(1)}/return-code")]
    public Task<IActionResult> ReturnCode(int id, CancellationToken ct) => ExecuteAsync(user => service.IssueCodeAsync(id, user, true, ct, returning: true));
    [HttpPost("assignments/{id:long:min(1)}/return")]
    public Task<IActionResult> StartReturn(long id, DeliveryExceptionRequest r, CancellationToken ct) => ExecuteAsync(user => service.StartReturnAsync(id, user, r, ct));
    [HttpPost("assignments/{id:long:min(1)}/returned")]
    public Task<IActionResult> Returned(long id, DeliveryProgressRequest r, CancellationToken ct) => ExecuteAsync(user => service.AdvanceAsync(id, user, DeliveryStatus.Returned, r, ct));
    [Authorize(Roles = "Admin"), HttpPost("/api/Admin/deliveries/{id:long:min(1)}/release")]
    public Task<IActionResult> Release(long id, DeliveryExceptionRequest r, CancellationToken ct) => ExecuteAsync(user => service.ReleaseAsync(id, user, r, ct));
    [HttpGet("orders/{id:int:min(1)}")]
    public Task<IActionResult> Order(int id, CancellationToken ct) => ExecuteAsync(user => service.GetOrderAsync(id, user, ct));
    [HttpPost("orders/{id:int:min(1)}/pickup-code")]
    public Task<IActionResult> PickupCode(int id, CancellationToken ct) => ExecuteAsync(user => service.IssueCodeAsync(id, user, true, ct));
    [HttpPost("orders/{id:int:min(1)}/dropoff-code")]
    public Task<IActionResult> DropoffCode(int id, CancellationToken ct) => ExecuteAsync(user => service.IssueCodeAsync(id, user, false, ct));
    [HttpGet("assignments/{id:long:min(1)}")]
    public Task<IActionResult> Assignment(long id, CancellationToken ct) => ExecuteAsync(user => service.GetAssignmentAsync(id, user, ct));
    [HttpPost("assignments/{id:long:min(1)}/at-pickup")]
    public Task<IActionResult> AtPickup(long id, DeliveryProgressRequest r, CancellationToken ct) => ExecuteAsync(user => service.AdvanceAsync(id, user, DeliveryStatus.AtPickup, r, ct));
    [HttpPost("assignments/{id:long:min(1)}/pickup")]
    public Task<IActionResult> Pickup(long id, DeliveryProgressRequest r, CancellationToken ct) => ExecuteAsync(user => service.AdvanceAsync(id, user, DeliveryStatus.PickedUp, r, ct));
    [HttpPost("assignments/{id:long:min(1)}/at-dropoff")]
    public Task<IActionResult> AtDropoff(long id, DeliveryProgressRequest r, CancellationToken ct) => ExecuteAsync(user => service.AdvanceAsync(id, user, DeliveryStatus.AtDropoff, r, ct));
    [HttpPost("assignments/{id:long:min(1)}/deliver")]
    public Task<IActionResult> Deliver(long id, DeliveryProgressRequest r, CancellationToken ct) => ExecuteAsync(user => service.AdvanceAsync(id, user, DeliveryStatus.Delivered, r, ct));
}
