using HomemadeFood.Api.DTOs.Common;
using HomemadeFood.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
namespace HomemadeFood.Api.Controllers;
public sealed class AddressConflictFilterAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is not AddressConflictException) return;
        context.Result = new ObjectResult(ApiResponse<object>.Fail("ADDRESS_CONFLICT", context.Exception.Message)) { StatusCode = 409 };
        context.ExceptionHandled = true;
    }
}
