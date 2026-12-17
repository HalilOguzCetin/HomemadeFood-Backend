using HomemadeFood.Api.Constants;
using HomemadeFood.Api.DTOs.Courier;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Infrastructure;
using HomemadeFood.Api.Interfaces;

namespace HomemadeFood.Api.Services;

// Reuses the courier repository's serializable transaction and concurrency handling.
// Codes are returned only to the producer/customer, never to a courier or logs.
public sealed class DeliveryProgressService(ICourierRepository repo, IVerificationCodeService codes, IAppClock clock)
{
    private static CourierOperationException Missing() => new(404, "DELIVERY_NOT_FOUND", "Teslimat bulunamadı.");
    private static CourierOperationException Conflict(string text) => new(409, "DELIVERY_CONFLICT", text);
    private static DeliveryDetailsResponse Map(Delivery d) => new(d.Id, d.OrderId, d.Status.ToString(), d.Order.Status,
        d.Version, d.PickupAddress, d.PickupLatitude, d.PickupLongitude, d.DropoffAddress,
        d.DropoffLatitude, d.DropoffLongitude, d.PickedUpAt, d.DeliveredAt,
        d.Order.ProducerProfile.BusinessName, d.Order.ProducerProfile.User.Phone ?? "", d.Order.Customer.Phone ?? "", d.Order.CustomerNote,
        d.Order.PaymentMethod, d.Order.TotalPrice, d.Order.OrderItems.Select(x => new DeliveryItemResponse(x.FoodName, x.Quantity, x.UnitTypeSnapshot)).ToList());
    private static DeliveryDetailsResponse MapCourier(Delivery d) => d.Status is DeliveryStatus.Delivered or DeliveryStatus.Returned
        ? Map(d) with { PickupAddress = "", DropoffAddress = "", PickupLatitude = 0, PickupLongitude = 0, DropoffLatitude = 0, DropoffLongitude = 0,
            ProducerPhone = "", CustomerPhone = "", CustomerNote = "", Items = Array.Empty<DeliveryItemResponse>() }
        : Map(d);
    private async Task<DeliveryAssignment> OwnAssignment(long id, int user, CancellationToken ct)
    {
        var profile = await repo.GetProfileByUserAsync(user, ct);
        if (profile == null || !profile.User.IsActive || profile.ApprovalStatus != CourierApprovalStatus.Approved
            || (await repo.GetProviderAsync(profile.DeliveryProviderId, ct))?.IsActive != true)
            throw new CourierOperationException(403, "COURIER_NOT_APPROVED", "Aktif ve onaylı kurye profili gereklidir.");
        var a = await repo.GetAssignmentAsync(id, ct) ?? throw Missing();
        if (a.CourierProfileId != profile.Id || a.Status is not (DeliveryAssignmentStatus.Accepted or DeliveryAssignmentStatus.Completed)) throw Missing();
        return a;
    }

    public Task<DeliveryDetailsResponse> GetAssignmentAsync(long id, int user, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var a = await OwnAssignment(id, user, ct);
        // Completed tasks keep an audit trail but no longer disclose private addresses.
        if (a.Status != DeliveryAssignmentStatus.Accepted) throw Missing();
        return Map(a.Delivery);
    }, ct);

    public Task<DeliveryDetailsResponse> GetOrderAsync(int orderId, int user, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var order = await repo.GetOrderAsync(orderId, ct) ?? throw Missing();
        if (order.CustomerId != user && order.ProducerProfile.UserId != user) throw Missing();
        var d = await repo.GetDeliveryByOrderAsync(orderId, ct) ?? throw Missing();
        d.Order = order;
        return Map(d);
    }, ct);

    public Task<DeliveryCodeResponse> IssueCodeAsync(int orderId, int user, bool pickup, CancellationToken ct, bool returning = false) => repo.InTransactionAsync(async () =>
    {
        var order = await repo.GetOrderAsync(orderId, ct) ?? throw Missing();
        if ((pickup ? order.ProducerProfile.UserId : order.CustomerId) != user) throw Missing();
        var d = await repo.GetDeliveryByOrderAsync(orderId, ct) ?? throw Missing();
        var eligible = returning ? d.Status == DeliveryStatus.Returning : pickup ? d.Status is DeliveryStatus.Assigned or DeliveryStatus.AtPickup
            : d.Status is DeliveryStatus.PickedUp or DeliveryStatus.AtDropoff;
        if (!eligible || (pickup && !returning ? order.Status != OrderStatuses.Ready : order.Status != OrderStatuses.OutForDelivery))
            throw Conflict("Sipariş henüz bu teslim koduna uygun değil.");
        var expiry = pickup ? d.PickupCodeExpiresAt : d.DropoffCodeExpiresAt;
        // Rotation cannot bypass a lockout and is rate limited per delivery.
        var attempts = pickup ? d.PickupCodeFailedAttempts : d.DropoffCodeFailedAttempts;
        if (attempts >= 5 && expiry > clock.UtcNow) throw Conflict("Çok sayıda hatalı deneme. Kodun süresinin dolmasını bekleyin.");
        if (expiry > clock.UtcNow.AddMinutes(14)) throw Conflict("Yeni kod için en az bir dakika bekleyin.");
        var code = codes.GenerateSixDigitCode();
        var purpose = returning ? "Return" : pickup ? "Pickup" : "Dropoff";
        var hash = codes.HashSecret($"delivery:{d.Id}:{purpose}:{code}");
        var expiresAt = clock.UtcNow.AddMinutes(15);
        if (pickup) { d.PickupCodeHash = hash; d.PickupCodeExpiresAt = expiresAt; d.PickupCodeFailedAttempts = 0; }
        else { d.DropoffCodeHash = hash; d.DropoffCodeExpiresAt = expiresAt; d.DropoffCodeFailedAttempts = 0; }
        d.Version++; d.UpdatedAt = clock.UtcNow;
        repo.AddEvent(new DeliveryEvent { DeliveryId = d.Id, ActorUserId = user, EventType = purpose + "CodeIssued", CreatedAt = clock.UtcNow });
        return new DeliveryCodeResponse(code, expiresAt, purpose);
    }, ct);

    public Task<DeliveryDetailsResponse> StartReturnAsync(long id, int user, DeliveryExceptionRequest r, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var a = await OwnAssignment(id, user, ct); var d = a.Delivery;
        if (d.Status == DeliveryStatus.Returning) return Map(d);
        if (a.Status != DeliveryAssignmentStatus.Accepted || d.Version != r.ExpectedVersion || d.Status is not (DeliveryStatus.PickedUp or DeliveryStatus.AtDropoff)
            || d.Order.Status != OrderStatuses.OutForDelivery) throw Conflict("İade yalnızca teslim alınmış ve tamamlanmamış görevde başlatılabilir.");
        if (r.Reason.Trim().Length < 3) throw new CourierOperationException(400, "VALIDATION_ERROR", "İade gerekçesi gereklidir.");
        var previous = d.Status;
        d.Status = DeliveryStatus.Returning; d.Version++; d.UpdatedAt = clock.UtcNow;
        d.DropoffCodeHash = null; d.DropoffCodeExpiresAt = null;
        d.PickupCodeHash = null; d.PickupCodeExpiresAt = null; d.PickupCodeFailedAttempts = 0;
        repo.AddEvent(new DeliveryEvent { DeliveryId = d.Id, ActorUserId = user, EventType = "Returning", FromStatus = previous, ToStatus = d.Status, Reason = r.Reason.Trim(), CreatedAt = clock.UtcNow });
        return Map(d);
    }, ct);

    public Task<DeliveryDetailsResponse> ReleaseAsync(long id, int admin, DeliveryExceptionRequest r, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var d = await repo.GetDeliveryAsync(id, ct) ?? throw Missing();
        if (d.Status == DeliveryStatus.AwaitingAssignment) return Map(d);
        if (d.Version != r.ExpectedVersion || d.Status is not (DeliveryStatus.Offered or DeliveryStatus.Assigned or DeliveryStatus.AtPickup))
            throw Conflict("Teslim alınmış siparişin ataması kaldırılamaz. İade akışını kullanın.");
        if (r.Reason.Trim().Length < 3) throw new CourierOperationException(400, "VALIDATION_ERROR", "Atama kaldırma gerekçesi gereklidir.");
        foreach (var a in await repo.GetActiveAssignmentsAsync(0, d.Id, ct))
        { a.Status = DeliveryAssignmentStatus.Cancelled; a.EndedAt = clock.UtcNow; a.Version++; }
        var previous = d.Status;
        d.Status = DeliveryStatus.AwaitingAssignment; d.Version++; d.UpdatedAt = clock.UtcNow;
        d.PickupCodeHash = null; d.PickupCodeExpiresAt = null; d.PickupCodeFailedAttempts = 0;
        repo.AddEvent(new DeliveryEvent { DeliveryId = d.Id, ActorUserId = admin, EventType = "AssignmentReleased", FromStatus = previous, ToStatus = d.Status, Reason = r.Reason.Trim(), CreatedAt = clock.UtcNow });
        return Map(d);
    }, ct);

    public async Task<DeliveryDetailsResponse> AdvanceAsync(long id, int user, DeliveryStatus next, DeliveryProgressRequest r, CancellationToken ct)
    {
        // A wrong code must commit its attempt counter before returning an error.
        var result = await repo.InTransactionAsync(async () =>
        {
            var a = await OwnAssignment(id, user, ct);
            var d = a.Delivery;
            if (d.Status == next) return (Details: MapCourier(d), Error: (string?)null);
            if (a.Status != DeliveryAssignmentStatus.Accepted || d.Version != r.ExpectedVersion) throw Conflict("Görev değişti; güncel bilgileri alın.");
            var previous = next switch
            {
                DeliveryStatus.AtPickup => DeliveryStatus.Assigned,
                DeliveryStatus.PickedUp => DeliveryStatus.AtPickup,
                DeliveryStatus.AtDropoff => DeliveryStatus.PickedUp,
                DeliveryStatus.Delivered => DeliveryStatus.AtDropoff,
                DeliveryStatus.Returned => DeliveryStatus.Returning,
                _ => throw Conflict("Geçersiz teslimat adımı.")
            };
            if (d.Status != previous || d.Order.Status is OrderStatuses.Cancelled or OrderStatuses.Rejected or OrderStatuses.Delivered)
                throw Conflict("Teslimat adımları sırayla tamamlanmalıdır.");
            if (next is DeliveryStatus.AtPickup && d.Order.Status is not (OrderStatuses.Accepted or OrderStatuses.Preparing or OrderStatuses.Ready))
                throw Conflict("Sipariş teslim almaya uygun değil.");
            if (next == DeliveryStatus.PickedUp && d.Order.Status != OrderStatuses.Ready) throw Conflict("Üretici siparişi hazır olarak işaretlemelidir.");
            if (next is DeliveryStatus.AtDropoff or DeliveryStatus.Delivered or DeliveryStatus.Returned && d.Order.Status != OrderStatuses.OutForDelivery) throw Conflict("Sipariş yolda değil.");
            if (next is DeliveryStatus.PickedUp or DeliveryStatus.Delivered or DeliveryStatus.Returned)
            {
                var pickup = next is DeliveryStatus.PickedUp or DeliveryStatus.Returned;
                var hash = pickup ? d.PickupCodeHash : d.DropoffCodeHash;
                var expiry = pickup ? d.PickupCodeExpiresAt : d.DropoffCodeExpiresAt;
                var attempts = pickup ? d.PickupCodeFailedAttempts : d.DropoffCodeFailedAttempts;
                if (hash == null || expiry == null || expiry <= clock.UtcNow || attempts >= 5) throw Conflict("Teslim kodu yok, süresi dolmuş veya deneme sınırına ulaşılmış.");
                var purpose = next == DeliveryStatus.Returned ? "Return" : pickup ? "Pickup" : "Dropoff";
                if (r.Code == null || !codes.VerifySecret($"delivery:{d.Id}:{purpose}:{r.Code}", hash))
                {
                    if (pickup) d.PickupCodeFailedAttempts++; else d.DropoffCodeFailedAttempts++;
                    d.Version++; d.UpdatedAt = clock.UtcNow;
                    return (Details: Map(d), Error: (string?)"Teslim kodu hatalı. Görevi yenileyerek tekrar deneyin.");
                }
                d.Order.Status = next == DeliveryStatus.Returned ? OrderStatuses.Cancelled : pickup ? OrderStatuses.OutForDelivery : OrderStatuses.Delivered;
                d.Order.StatusVersion++; d.Order.StatusUpdatedAt = clock.UtcNow;
                if (next == DeliveryStatus.PickedUp) { d.PickedUpAt = clock.UtcNow; d.PickupCodeHash = null; }
                else {
                    if (next == DeliveryStatus.Delivered) d.DeliveredAt = clock.UtcNow;
                    d.PickupCodeHash = null; d.DropoffCodeHash = null;
                    a.Status = DeliveryAssignmentStatus.Completed; a.EndedAt = clock.UtcNow; a.Version++;
                }
            }
            d.Status = next; d.Version++; d.UpdatedAt = clock.UtcNow;
            repo.AddEvent(new DeliveryEvent { DeliveryId = d.Id, ActorUserId = user, EventType = next.ToString(), FromStatus = previous, ToStatus = next, CreatedAt = clock.UtcNow });
            return (Details: MapCourier(d), Error: (string?)null);
        }, ct);
        if (result.Error != null) throw new CourierOperationException(400, "INVALID_DELIVERY_CODE", result.Error);
        return result.Details;
    }
}
