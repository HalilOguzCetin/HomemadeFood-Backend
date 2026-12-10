using System.Security.Claims;
using HomemadeFood.Api.DTOs.Common;
using HomemadeFood.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HomemadeFood.Api.Controllers;

public abstract class CourierApiControllerBase : ControllerBase
{
    protected async Task<IActionResult> ExecuteAsync<T>(Func<int, Task<T>> operation)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || userId <= 0)
            return Unauthorized(ApiResponse<object>.Fail("UNAUTHORIZED", "Kullanıcı bilgisi alınamadı."));
        try { return Ok(ApiResponse<T>.Succeed(await operation(userId))); }
        catch (CourierOperationException ex)
        { return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Code, ex.Message)); }
    }
}
