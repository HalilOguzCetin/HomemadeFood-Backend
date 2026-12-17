using HomemadeFood.Api.Interfaces;
using HomemadeFood.Api.DTOs.Courier;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomemadeFood.Api.Controllers;

// Approval is checked against the database on every request, not supplied by the client.
[ApiController]
[Route("api/Courier")]
[Authorize]
[NonController]
public sealed class CourierController(ICourierService service) : CourierApiControllerBase
{
    [HttpPost("heartbeat")]
    public Task<IActionResult> Heartbeat(CancellationToken ct)
        => ExecuteAsync(user => service.HeartbeatAsync(user, ct));
    [HttpGet("my-availability")]
    public Task<IActionResult> Availability(CancellationToken ct)
        => ExecuteAsync(user => service.GetMyAvailabilityAsync(user, ct));
    [HttpPut("my-availability")]
    public Task<IActionResult> SetAvailability(UpdateCourierAvailabilityRequest request, CancellationToken ct)
        => ExecuteAsync(user => service.UpdateMyAvailabilityAsync(user, request, ct));
    [HttpGet("my-assignments")]
    public Task<IActionResult> Assignments(CancellationToken ct)
        => ExecuteAsync(user => service.GetMyAssignmentsAsync(user, ct));
    [HttpPost("assignments/{id:long:min(1)}/accept")]
    public Task<IActionResult> Accept(long id, CancellationToken ct)
        => ExecuteAsync(user => service.RespondAsync(id, user, true, ct));
    [HttpPost("assignments/{id:long:min(1)}/decline")]
    public Task<IActionResult> Decline(long id, CancellationToken ct)
        => ExecuteAsync(user => service.RespondAsync(id, user, false, ct));
}
