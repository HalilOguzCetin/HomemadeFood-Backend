using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.DTOs.Common;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Controllers;

public sealed class ExternalDeliveryCreate
{
    [Range(1, int.MaxValue)] public int OrderId { get; set; }
}
public sealed class ExternalDeliveryRetry { [Range(1,int.MaxValue)] public int ExpectedVersion { get; set; } }
public sealed class ExternalDeliveryStep
{
    [Range(1, int.MaxValue)] public int ExpectedVersion { get; set; }
    [Required, RegularExpression("^(Assigned|AtPickup|PickedUp|AtDropoff|Delivered|Cancelled|Returning|Returned)$")]
    public string Status { get; set; } = "";
}
public sealed record ExternalDeliveryView(long Id, int OrderId, string Status, string OrderStatus,
    int Version, bool IsDemo, string ProviderName, string? ExternalReference);

// No real provider credentials or network requests. A production adapter is deliberately
// unavailable until the provider contract, callback authentication and capabilities are known.
[ApiController, Authorize, Route("api/ExternalDelivery")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ExternalDeliveryController(AppDbContext db, IWebHostEnvironment environment,
    IConfiguration configuration) : CourierApiControllerBase
{
    private static bool IsConflict(Exception error) {
        for (Exception? current = error; current != null; current = current.InnerException)
            if (current is MySqlConnector.MySqlException { Number: 1062 or 1205 or 1213 }) return true;
        return false;
    }
    private bool DemoEnabled => environment.IsDevelopment() && configuration.GetValue<bool>("Delivery:DemoEnabled");
    private static ExternalDeliveryView View(Delivery d) => new(d.Id, d.OrderId, d.Status.ToString(), d.Order.Status,
        d.Version, d.IsDemo, d.IsDemo ? "Demo teslimat sağlayıcısı" : "Dış teslimat sağlayıcısı", d.ExternalReference);
    private IQueryable<Delivery> Query => db.Deliveries.Include(x => x.Order).ThenInclude(x => x.ProducerProfile);
    private IActionResult Error(int status, string code, string message) => StatusCode(status, ApiResponse<object>.Fail(code, message));

    [HttpGet("orders/{id:int:min(1)}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => await ExecuteAsync(async user =>
    {
        var delivery = await Query.SingleOrDefaultAsync(x => x.OrderId == id && x.IsExternal, ct);
        if (delivery == null || (!User.IsInRole("Admin") && delivery.Order.CustomerId != user && delivery.Order.ProducerProfile.UserId != user))
            throw new HomemadeFood.Api.Infrastructure.CourierOperationException(404, "DELIVERY_NOT_FOUND", "Teslimat bulunamadı.");
        return View(delivery);
    });

    [Authorize(Roles = "Admin"), HttpGet("admin")]
    public async Task<IActionResult> List([FromQuery, Range(1,10000)] int page = 1, CancellationToken ct = default) =>
        Ok(ApiResponse<object>.Succeed(new { demoEnabled = DemoEnabled, liveProviderAvailable = false,
            deliveries = (await Query.AsNoTracking().Where(x => x.IsExternal).OrderByDescending(x => x.Id).Skip((page-1)*50).Take(50).ToListAsync(ct)).Select(View) }));

    [Authorize(Roles = "Admin"), HttpGet("admin/{id:long:min(1)}/events")]
    public async Task<IActionResult> History(long id, CancellationToken ct)
    {
        if (!await db.Deliveries.AsNoTracking().AnyAsync(x => x.Id == id && x.IsExternal, ct))
            return Error(404, "DELIVERY_NOT_FOUND", "Teslimat bulunamadı.");
        var rows = await db.DeliveryEvents.AsNoTracking().Where(x => x.DeliveryId == id)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.EventType, x.FromStatus, x.ToStatus, x.CreatedAt })
            .ToListAsync(ct);
        return Ok(ApiResponse<object>.Succeed(rows.Select(x => new {
            x.Id, x.EventType, fromStatus = x.FromStatus?.ToString(),
            toStatus = x.ToStatus?.ToString(), x.CreatedAt,
        })));
    }

    [Authorize(Roles = "Admin"), HttpGet("eligible-orders")]
    public async Task<IActionResult> Eligible([FromQuery, Range(1,10000)] int page=1, CancellationToken ct=default) =>
        Ok(ApiResponse<object>.Succeed(await db.Orders.AsNoTracking()
            .Where(x=>(x.Status=="Accepted"||x.Status=="Preparing"||x.Status=="Ready")&&
                x.Customer.IsActive&&x.ProducerProfile.User.IsActive&&x.ProducerProfile.IsApproved&&
                !db.Deliveries.Any(d=>d.OrderId==x.Id))
            .OrderByDescending(x=>x.Id).Skip((page-1)*50).Take(50)
            .Select(x=>new {orderId=x.Id,businessName=x.ProducerProfile.BusinessName,status=x.Status}).ToListAsync(ct)));

    [Authorize(Roles = "Admin"), HttpPost("requests")]
    public IActionResult LiveRequest() => Error(503, "PROVIDER_NOT_CONFIGURED", "Henüz anlaşmalı teslimat sağlayıcısı bağlı değil. Gerçek kurye çağrılamaz.");

    [Authorize(Roles = "Admin"), HttpPost("demo/requests")]
    public async Task<IActionResult> Create(ExternalDeliveryCreate request, CancellationToken ct)
    {
        if (!DemoEnabled) return Error(404, "NOT_FOUND", "Demo teslimat kapalı.");
        try {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var order = await db.Orders.Include(x => x.Customer).Include(x => x.ProducerProfile).ThenInclude(x => x.User).SingleOrDefaultAsync(x => x.Id == request.OrderId, ct);
            if (order == null) return Error(404, "ORDER_NOT_FOUND", "Sipariş bulunamadı.");
            var existing = await Query.SingleOrDefaultAsync(x => x.OrderId == order.Id, ct);
            if (existing != null) {
                if (!existing.IsExternal || !existing.IsDemo) return Error(409,"DELIVERY_CONFLICT","Siparişin farklı bir teslimat kaydı var.");
                return Ok(ApiResponse<ExternalDeliveryView>.Succeed(View(existing)));
            }
            if (order.Status is not ("Accepted" or "Preparing" or "Ready") || !order.Customer.IsActive || !order.ProducerProfile.User.IsActive || !order.ProducerProfile.IsApproved)
                return Error(409,"DELIVERY_CONFLICT","Aktif ve onaylı üreticinin kabul edilmiş siparişi gereklidir.");
            if (!double.IsFinite(order.DeliveryLatitude) || !double.IsFinite(order.DeliveryLongitude) || Math.Abs(order.DeliveryLatitude)>90 || Math.Abs(order.DeliveryLongitude)>180 || string.IsNullOrWhiteSpace(order.DeliveryAddress))
                return Error(409,"ADDRESS_INVALID","Teslimat adresi geçersiz.");
            var provider = await db.DeliveryProviders.SingleOrDefaultAsync(x => x.Name == "HomemadeFood Demo Provider", ct);
            if (provider == null) { provider = new() {Name="HomemadeFood Demo Provider",IsActive=true}; db.Add(provider); }
            var area = await db.ServiceAreas.SingleOrDefaultAsync(x=>x.Code=="HF-DEMO-NOT-LIVE",ct);
            if (area == null) { area = new() {Code="HF-DEMO-NOT-LIVE",Name="Demo — gerçek hizmet bölgesi değildir",City="Demo",BoundaryGeoJson="{}",IsActive=false};db.Add(area); }
            var delivery = new Delivery {Order=order,DeliveryProvider=provider,ServiceArea=area,IsExternal=true,IsDemo=true,
                ExternalReference="demo-"+Guid.NewGuid().ToString("N"), PickupAddress=order.ProducerProfile.Address,
                PickupLatitude=order.ProducerProfile.Latitude,PickupLongitude=order.ProducerProfile.Longitude,
                DropoffAddress=order.DeliveryAddress,DropoffLatitude=order.DeliveryLatitude,DropoffLongitude=order.DeliveryLongitude};
            order.StatusVersion++;
            db.Add(delivery); db.Add(new DeliveryEvent {Delivery=delivery,EventType="ExternalDemoRequested",ActorUserId=int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),Reason="Simulation only; no courier requested"});
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return Ok(ApiResponse<ExternalDeliveryView>.Succeed(View(delivery)));
        } catch (Exception e) when(IsConflict(e)) { return Error(409,"DELIVERY_CONFLICT","Kayıt değişti. Listeyi yenileyin."); }
          catch (MySqlConnector.MySqlException e) when(e.Number is 1205 or 1213) { return Error(409,"DELIVERY_CONFLICT","Eşzamanlı işlem. Listeyi yenileyin."); }
    }

    [Authorize(Roles = "Admin"), HttpPost("demo/{id:long:min(1)}/retry")]
    public async Task<IActionResult> Retry(long id, ExternalDeliveryRetry request, CancellationToken ct) {
        if(!DemoEnabled) return Error(404,"NOT_FOUND","Demo teslimat kapalı.");
        try {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            var d=await Query.Include(x=>x.Order.Customer).Include(x=>x.Order.ProducerProfile.User).SingleOrDefaultAsync(x=>x.Id==id&&x.IsExternal&&x.IsDemo,ct);
            if(d==null) return Error(404,"DELIVERY_NOT_FOUND","Teslimat bulunamadı.");
            if(d.Status==DeliveryStatus.AwaitingAssignment && d.Version==request.ExpectedVersion+1 &&
                await db.DeliveryEvents.AnyAsync(x=>x.DeliveryId==id&&x.EventType=="ExternalDemoRetried",ct))
                return Ok(ApiResponse<ExternalDeliveryView>.Succeed(View(d)));
            if(d.Version!=request.ExpectedVersion||d.Status!=DeliveryStatus.Cancelled||d.PickedUpAt!=null||
                d.Order.Status is not ("Accepted" or "Preparing" or "Ready")||!d.Order.Customer.IsActive||
                !d.Order.ProducerProfile.User.IsActive||!d.Order.ProducerProfile.IsApproved)
                return Error(409,"DELIVERY_CONFLICT","Yalnızca teslim alınmadan iptal edilmiş, aktif siparişin taşıması yeniden istenebilir.");
            d.Status=DeliveryStatus.AwaitingAssignment;d.Version++;d.UpdatedAt=DateTime.UtcNow;
            d.ExternalReference="demo-"+Guid.NewGuid().ToString("N");d.Order.StatusVersion++;
            db.Add(new DeliveryEvent {Delivery=d,ActorUserId=int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),
                EventType="ExternalDemoRetried",FromStatus=DeliveryStatus.Cancelled,ToStatus=DeliveryStatus.AwaitingAssignment,Reason="Simulation only"});
            await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
            return Ok(ApiResponse<ExternalDeliveryView>.Succeed(View(d)));
        } catch(Exception e) when(IsConflict(e)) {return Error(409,"DELIVERY_CONFLICT","Kayıt değişti. Yenileyin.");}
    }

    [Authorize(Roles = "Admin"), HttpPost("demo/{id:long:min(1)}/events")]
    public async Task<IActionResult> Advance(long id, ExternalDeliveryStep request, CancellationToken ct)
    {
        if (!DemoEnabled) return Error(404,"NOT_FOUND","Demo teslimat kapalı.");
        try {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            var d=await Query.SingleOrDefaultAsync(x=>x.Id==id && x.IsExternal && x.IsDemo,ct);
            if(d==null) return Error(404,"DELIVERY_NOT_FOUND","Teslimat bulunamadı.");
            var next=Enum.Parse<DeliveryStatus>(request.Status);
            // Repeated identical events have no duplicate side effects.
            if(d.Status==next) return Ok(ApiResponse<ExternalDeliveryView>.Succeed(View(d)));
            if(d.Version!=request.ExpectedVersion) return Error(409,"DELIVERY_CONFLICT","Güncel sürümü alın.");
            var valid=(d.Status,next) switch {
                (DeliveryStatus.AwaitingAssignment,DeliveryStatus.Assigned)=>true,
                (DeliveryStatus.Assigned,DeliveryStatus.AtPickup)=>true,
                (DeliveryStatus.AtPickup,DeliveryStatus.PickedUp)=>d.Order.Status=="Ready",
                (DeliveryStatus.PickedUp,DeliveryStatus.AtDropoff)=>true,
                (DeliveryStatus.AtDropoff,DeliveryStatus.Delivered)=>true,
                (DeliveryStatus.PickedUp or DeliveryStatus.AtDropoff,DeliveryStatus.Returning)=>true,
                (DeliveryStatus.Returning,DeliveryStatus.Returned)=>true,
                (DeliveryStatus.AwaitingAssignment or DeliveryStatus.Assigned or DeliveryStatus.AtPickup,DeliveryStatus.Cancelled)=>true,
                _=>false };
            if(!valid) return Error(409,"INVALID_TRANSITION","Teslimat bu aşamaya geçirilemez.");
            var previous=d.Status; d.Status=next;d.Version++;d.UpdatedAt=DateTime.UtcNow;
            if(next==DeliveryStatus.PickedUp) {d.PickedUpAt=DateTime.UtcNow;d.Order.Status="OutForDelivery";}
            if(next==DeliveryStatus.Delivered) {d.DeliveredAt=DateTime.UtcNow;d.Order.Status="Delivered";}
            if(next==DeliveryStatus.Returned) d.Order.Status="Cancelled";
            d.Order.StatusVersion++;d.Order.StatusUpdatedAt=DateTime.UtcNow;
            db.Add(new DeliveryEvent {Delivery=d,EventType="ExternalDemoEvent",ActorUserId=int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),FromStatus=previous,ToStatus=next,Reason="Simulation only"});
            await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Ok(ApiResponse<ExternalDeliveryView>.Succeed(View(d)));
        } catch(Exception e) when(IsConflict(e)) {return Error(409,"DELIVERY_CONFLICT","Kayıt değişti. Yenileyin.");}
          catch(MySqlConnector.MySqlException e) when(e.Number is 1205 or 1213) {return Error(409,"DELIVERY_CONFLICT","Eşzamanlı işlem. Yenileyin.");}
    }
}
