using HomemadeFood.Api.Constants;
using HomemadeFood.Api.DTOs.Courier;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Infrastructure;
using HomemadeFood.Api.Interfaces;

namespace HomemadeFood.Api.Services;

public sealed class CourierService(ICourierRepository repo, IAppClock clock, ILogger<CourierService> logger) : ICourierService
{
    private static CourierOperationException Missing() => new(404, "COURIER_NOT_FOUND", "Kurye veya görev bulunamadı.");
    private static CourierOperationException Conflict(string message) => new(409, "COURIER_CONFLICT", message);
    private static CourierOperationException Forbidden() => new(403, "COURIER_NOT_APPROVED", "Aktif ve onaylı kurye profili gereklidir.");
    private static CourierProfileResponse Profile(CourierProfile p) => new(p.Id, p.UserId, p.DeliveryProviderId, p.ApprovalStatus.ToString(), p.VehicleType, p.VehiclePlate, p.HasThermalBag, p.Version);
    private static CourierAssignmentResponse Assignment(DeliveryAssignment a) => new(a.Id, a.DeliveryId, a.CourierProfileId, a.Status.ToString(), a.OfferedAt, a.ExpiresAt, a.AcceptedAt, a.Delivery?.Status.ToString());
    public Task<CourierAvailabilityResponse> HeartbeatAsync(int userId, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var p = await ApprovedAsync(userId, ct);
        var a = await repo.GetAvailabilityAsync(p.Id, ct) ?? throw Missing();
        // A heartbeat never switches an offline courier online or changes their break setting.
        if (a.IsOnline) { a.LastSeenAt = clock.UtcNow; a.Version++; }
        await ExpireOffersAsync(p.Id, null, ct);
        return await AvailabilityAsync(a, ct);
    }, ct);
    private async Task<CourierProfile> ApprovedAsync(int userId, CancellationToken ct)
    {
        var profile = await repo.GetProfileByUserAsync(userId, ct) ?? throw Forbidden();
        if (profile.ApprovalStatus != CourierApprovalStatus.Approved || !profile.User.IsActive || (await repo.GetProviderAsync(profile.DeliveryProviderId, ct))?.IsActive != true) throw Forbidden();
        return profile;
    }

    public Task<List<CourierProfileResponse>> ListAsync(int page, CancellationToken ct) => ListCoreAsync(page, ct);
    private async Task<List<CourierProfileResponse>> ListCoreAsync(int page, CancellationToken ct) => (await repo.GetProfilesAsync((page - 1) * 50, 50, ct)).Select(Profile).ToList();
    public async Task<List<DeliveryDispatchResponse>> ListDeliveriesAsync(int page, CancellationToken ct) => (await repo.GetDeliveriesAsync((page - 1) * 50, ct)).Select(x => new DeliveryDispatchResponse(x.Id, x.OrderId, x.DeliveryProviderId, x.ServiceAreaId, x.Status.ToString(), x.Order.Status, x.Version)).ToList();

    public Task<CourierProfileResponse> CreateAsync(CreateCourierRequest r, int adminId, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        if (!await repo.ActiveUserExistsAsync(r.UserId, ct)) throw Missing();
        if (await repo.GetProfileByUserAsync(r.UserId, ct) != null) throw Conflict("Bu kullanıcının kurye profili zaten var.");
        if ((await repo.GetProviderAsync(r.DeliveryProviderId, ct))?.IsActive != true) throw Conflict("Aktif teslimat sağlayıcısı seçilmelidir.");
        var areas = r.ServiceAreaIds.Distinct().ToArray();
        foreach (var area in areas) if (area <= 0 || !await repo.CoversAreaAsync(r.DeliveryProviderId, area, ct)) throw Conflict("Bölge aktif değil veya sağlayıcının hizmet kapsamında değil.");
        var profile = new CourierProfile { UserId = r.UserId, DeliveryProviderId = r.DeliveryProviderId, VehicleType = r.VehicleType, VehiclePlate = r.VehiclePlate.Trim(), HasThermalBag = r.HasThermalBag, CreatedAt = clock.UtcNow };
        if (profile.VehiclePlate.Length < 2) throw new CourierOperationException(400, "VALIDATION_ERROR", "Araç bilgisi geçersiz.");
        repo.AddProfile(profile, areas);
        await repo.SaveAsync(ct);
        logger.LogInformation("Courier profile {CourierId} created by admin {AdminId}", profile.Id, adminId);
        return Profile(profile);
    }, ct);

    public Task<CourierProfileResponse> ReviewAsync(int id, ReviewCourierRequest r, int adminId, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var p = await repo.GetProfileAsync(id, ct) ?? throw Missing();
        if (p.Version != r.ExpectedVersion) throw Conflict("Kurye kaydı değişti; güncel sürümü alın.");
        var next = Enum.Parse<CourierApprovalStatus>(r.Status);
        if (r.Reason.Trim().Length < 3) throw new CourierOperationException(400, "VALIDATION_ERROR", "İşlem gerekçesi gereklidir.");
        if (p.ApprovalStatus == next) return Profile(p);
        if (next == CourierApprovalStatus.Rejected && p.ApprovalStatus != CourierApprovalStatus.Pending) throw Conflict("Yalnızca bekleyen başvuru reddedilebilir.");
        if (next == CourierApprovalStatus.Suspended && p.ApprovalStatus != CourierApprovalStatus.Approved) throw Conflict("Yalnızca onaylı kurye askıya alınabilir.");
        if (next == CourierApprovalStatus.Approved)
        {
            if (!p.User.IsActive || !await repo.HasEnabledAreaAsync(p.Id, p.DeliveryProviderId, ct)) throw Conflict("Aktif kullanıcı, sağlayıcı ve hizmet bölgesi gereklidir.");
        }
        else
        {
            await ExpireOffersAsync(p.Id, null, ct);
            if ((await repo.GetActiveAssignmentsAsync(p.Id, null, ct)).Any()) throw Conflict("Aktif görev sonuçlandırılmadan kurye kapatılamaz.");
        }
        var old = p.ApprovalStatus;
        p.ApprovalStatus = next; p.Version++;
        var availability = await repo.GetAvailabilityAsync(p.Id, ct) ?? throw Conflict("Kurye müsaitlik kaydı eksik.");
        availability.IsOnline = false; availability.IsAvailable = false; availability.Version++;
        logger.LogInformation("Courier {CourierId} approval {OldStatus} -> {NewStatus} by admin {AdminId}; reason: {Reason}", id, old, next, adminId, r.Reason.Trim());
        return Profile(p);
    }, ct);

    public Task<CourierAvailabilityResponse> GetMyAvailabilityAsync(int userId, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var p = await ApprovedAsync(userId, ct);
        await ExpireOffersAsync(p.Id, null, ct);
        var a = await repo.GetAvailabilityAsync(p.Id, ct) ?? throw Missing();
        return await AvailabilityAsync(a, ct);
    }, ct);

    public Task<CourierAvailabilityResponse> UpdateMyAvailabilityAsync(int userId, UpdateCourierAvailabilityRequest r, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var p = await ApprovedAsync(userId, ct);
        var a = await repo.GetAvailabilityAsync(p.Id, ct) ?? throw Missing();
        if (a.Version != r.ExpectedVersion) throw Conflict("Müsaitlik kaydı değişti; güncel sürümü alın.");
        if (r.IsAvailable && !r.IsOnline) throw new CourierOperationException(400, "VALIDATION_ERROR", "Çevrimdışı kurye müsait olamaz.");
        if (r.IsOnline && !await repo.HasEnabledAreaAsync(p.Id, p.DeliveryProviderId, ct)) throw Conflict("Aktif hizmet bölgesi bulunamadı.");
        await ExpireOffersAsync(p.Id, null, ct);
        if ((await repo.GetActiveAssignmentsAsync(p.Id, null, ct)).Any() && (!r.IsOnline || !r.IsAvailable)) throw Conflict("Aktif görev varken çevrimdışı veya molada durumuna geçilemez.");
        a.IsOnline = r.IsOnline; a.IsAvailable = r.IsAvailable; a.LastSeenAt = clock.UtcNow; a.Version++;
        return await AvailabilityAsync(a, ct);
    }, ct);

    private async Task<CourierAvailabilityResponse> AvailabilityAsync(CourierAvailability a, CancellationToken ct)
    {
        var busy = (await repo.GetActiveAssignmentsAsync(a.CourierProfileId, null, ct)).Any();
        var online = a.IsOnline && a.LastSeenAt >= clock.UtcNow.AddMinutes(-5);
        return new(a.CourierProfileId, online, online && a.IsAvailable && !busy, busy, a.LastSeenAt, a.Version);
    }

    private async Task ExpireOffersAsync(int courierId, long? deliveryId, CancellationToken ct)
    {
        foreach (var a in await repo.GetActiveAssignmentsAsync(courierId, deliveryId, ct))
        {
            if (a.Status != DeliveryAssignmentStatus.Offered || a.ExpiresAt > clock.UtcNow) continue;
            a.Status = DeliveryAssignmentStatus.Expired; a.EndedAt = clock.UtcNow; a.Version++;
            if (a.Delivery.Status == DeliveryStatus.Offered)
            {
                a.Delivery.Status = DeliveryStatus.AwaitingAssignment; a.Delivery.Version++; a.Delivery.UpdatedAt = clock.UtcNow;
            }
            repo.AddEvent(new DeliveryEvent { DeliveryId = a.DeliveryId, EventType = "OfferExpired", FromStatus = DeliveryStatus.Offered, ToStatus = a.Delivery.Status, CreatedAt = clock.UtcNow });
        }
        await repo.SaveAsync(ct);
    }

    public Task<CourierAssignmentResponse> AssignAsync(long id, AssignCourierRequest r, int adminId, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var d = await repo.GetDeliveryAsync(id, ct) ?? throw Missing();
        if (d.Version != r.ExpectedDeliveryVersion) throw Conflict("Teslimat kaydı değişti; güncel sürümü alın.");
        var p = await repo.GetProfileAsync(r.CourierProfileId, ct) ?? throw Missing();
        await ApprovedAsync(p.UserId, ct);
        if (p.DeliveryProviderId != d.DeliveryProviderId || !await repo.CoversAreaAsync(p.DeliveryProviderId, d.ServiceAreaId, ct) || !await repo.CourierCoversAreaAsync(p.Id, d.ServiceAreaId, ct)) throw Conflict("Kurye ve teslimatın sağlayıcısı veya hizmet bölgesi uyuşmuyor.");
        await ExpireOffersAsync(p.Id, d.Id, ct);
        if (d.Status != DeliveryStatus.AwaitingAssignment || !CanDispatch(d.Order.Status)) throw Conflict("Sipariş veya teslimat atamaya uygun değil.");
        var a = await repo.GetAvailabilityAsync(p.Id, ct) ?? throw Missing();
        if (!a.IsOnline || !a.IsAvailable || a.LastSeenAt == null || a.LastSeenAt < clock.UtcNow.AddMinutes(-5)) throw Conflict("Kurye müsait değil veya bağlantı bilgisi güncel değil.");
        if (await HasActiveAsync(p.Id, d.Id, ct)) throw Conflict("Kurye veya teslimatın aktif ataması var.");
        var assignment = new DeliveryAssignment { DeliveryId = d.Id, CourierProfileId = p.Id, AssignedByUserId = adminId, OfferedAt = clock.UtcNow, ExpiresAt = clock.UtcNow.AddSeconds(r.OfferSeconds) };
        repo.AddAssignment(assignment);
        d.Status = DeliveryStatus.Offered; d.Version++; d.UpdatedAt = clock.UtcNow;
        repo.AddEvent(new DeliveryEvent { DeliveryId = d.Id, ActorUserId = adminId, EventType = "CourierOffered", FromStatus = DeliveryStatus.AwaitingAssignment, ToStatus = DeliveryStatus.Offered, CreatedAt = clock.UtcNow });
        await repo.SaveAsync(ct);
        return Assignment(assignment);
    }, ct);

    private async Task<bool> HasActiveAsync(int courier, long delivery, CancellationToken ct) => (await repo.GetActiveAssignmentsAsync(courier, delivery, ct)).Any();
    private static bool CanDispatch(string status) => status is OrderStatuses.Accepted or OrderStatuses.Preparing or OrderStatuses.Ready;

    public Task<List<CourierAssignmentResponse>> GetMyAssignmentsAsync(int userId, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var p = await ApprovedAsync(userId, ct);
        await ExpireOffersAsync(p.Id, null, ct);
        return (await repo.GetMyAssignmentsAsync(p.Id, ct)).Select(Assignment).ToList();
    }, ct);

    public Task<CourierAssignmentResponse> RespondAsync(long id, int userId, bool accept, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var p = await ApprovedAsync(userId, ct);
        var a = await repo.GetAssignmentAsync(id, ct) ?? throw Missing();
        if (a.CourierProfileId != p.Id) throw Missing();
        if (a.Status == (accept ? DeliveryAssignmentStatus.Accepted : DeliveryAssignmentStatus.Declined)) return Assignment(a);
        if (a.Status != DeliveryAssignmentStatus.Offered || a.ExpiresAt <= clock.UtcNow) throw Conflict("Teklif sona erdi veya daha önce sonuçlandırıldı.");
        var d = a.Delivery;
        if (d.Status != DeliveryStatus.Offered || !CanDispatch(d.Order.Status)) throw Conflict("Sipariş veya teslimat bu işleme uygun değil.");
        if (accept)
        {
            if (p.DeliveryProviderId != d.DeliveryProviderId || !await repo.CoversAreaAsync(p.DeliveryProviderId, d.ServiceAreaId, ct) || !await repo.CourierCoversAreaAsync(p.Id, d.ServiceAreaId, ct)) throw Conflict("Hizmet bölgesi artık uygun değil.");
            var availability = await repo.GetAvailabilityAsync(p.Id, ct) ?? throw Missing();
            if (!availability.IsOnline || !availability.IsAvailable || availability.LastSeenAt < clock.UtcNow.AddMinutes(-5) || availability.LastSeenAt == null) throw Conflict("Müsaitlik bilgisini yenileyin.");
        }
        a.Status = accept ? DeliveryAssignmentStatus.Accepted : DeliveryAssignmentStatus.Declined;
        a.AcceptedAt = accept ? clock.UtcNow : null;
        a.EndedAt = accept ? null : clock.UtcNow; a.Version++;
        d.Status = accept ? DeliveryStatus.Assigned : DeliveryStatus.AwaitingAssignment;
        d.UpdatedAt = clock.UtcNow; d.Version++;
        repo.AddEvent(new DeliveryEvent { DeliveryId = d.Id, ActorUserId = userId, EventType = accept ? "CourierAccepted" : "CourierDeclined", FromStatus = DeliveryStatus.Offered, ToStatus = d.Status, CreatedAt = clock.UtcNow });
        return Assignment(a);
    }, ct);
}
