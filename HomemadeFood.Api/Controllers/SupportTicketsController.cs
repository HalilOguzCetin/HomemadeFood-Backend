using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HomemadeFood.Api.Constants;
using HomemadeFood.Api.DTOs.Common;
using HomemadeFood.Api.DTOs.Support;
using HomemadeFood.Api.Interfaces;
using HomemadeFood.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Controllers;

public abstract class SupportControllerBase : ControllerBase
{
    protected int Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:0;
    protected bool Admin => User.IsInRole(UserRoles.Admin);
    protected async Task<IActionResult> Execute<T>(Func<Task<T>> action,int success=200)
    {
        if(Actor<=0)return Unauthorized(ApiResponse<object>.Fail(ApiResponseCodes.Unauthorized,"Oturum doğrulanamadı."));
        try{return StatusCode(success,ApiResponse<T>.Succeed(await action()));}
        catch(SupportFault e){return StatusCode(e.Status,ApiResponse<object>.Fail(e.Status switch {404=>ApiResponseCodes.NotFound,409=>ApiResponseCodes.Conflict,401=>ApiResponseCodes.Unauthorized,429=>"RATE_LIMITED",_=>ApiResponseCodes.BadRequest},e.Message));}
        catch(DbUpdateConcurrencyException){return Conflict(ApiResponse<object>.Fail(ApiResponseCodes.Conflict,"Talep güncellendi. Yenileyip tekrar deneyin."));}
    }
}
[ApiController,Authorize,Route("api/Support/tickets")]
public sealed class SupportTicketsController(ISupportService service) : SupportControllerBase
{
    [HttpGet] public Task<IActionResult> List([FromQuery,Range(1,10000)]int page=1,[FromQuery]string? status=null,[FromQuery]string? context=null,CancellationToken ct=default)
        =>Execute(()=>service.ListAsync(Actor,false,page,status,context,ct));
    [HttpGet("{id:int:min(1)}")] public Task<IActionResult> Get(int id,[FromQuery,Range(1,int.MaxValue)]int? beforeMessageId=null,CancellationToken ct=default)
        =>Execute(()=>service.GetAsync(id,Actor,Admin,beforeMessageId,ct));
    [HttpPost] public async Task<IActionResult> Create(CreateSupportTicketRequest request,CancellationToken ct)
        =>await Execute(async()=>{var result=await service.CreateAsync(Actor,request,ct);return result.Detail;},200);
    [HttpPost("{id:int:min(1)}/messages")] public Task<IActionResult> Reply(int id,ReplySupportRequest request,CancellationToken ct)
        =>Execute(()=>service.ReplyAsync(id,Actor,Admin,request,ct));
}
[ApiController,Authorize(Roles=UserRoles.Admin),Route("api/Admin/support-tickets")]
public sealed class AdminSupportTicketsController(ISupportService service) : SupportControllerBase
{
    [HttpGet] public Task<IActionResult> List([FromQuery,Range(1,10000)]int page=1,[FromQuery]string? status=null,[FromQuery]string? context=null,CancellationToken ct=default)
        =>Execute(()=>service.ListAsync(Actor,true,page,status,context,ct));
    [HttpPut("{id:int:min(1)}/status")] public Task<IActionResult> Status(int id,ChangeSupportStatusRequest request,CancellationToken ct)
        =>Execute(()=>service.ChangeStatusAsync(id,Actor,request,ct));
}
