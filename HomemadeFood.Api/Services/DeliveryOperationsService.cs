using HomemadeFood.Api.Constants;
using HomemadeFood.Api.DTOs.Courier;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Helpers;
using HomemadeFood.Api.Infrastructure;
using HomemadeFood.Api.Interfaces;

namespace HomemadeFood.Api.Services;

public sealed class DeliveryOperationsService(ICourierRepository repo, IAppClock clock) : IDeliveryOperationsService
{
    private static CourierOperationException Missing() => new(404, "DELIVERY_RESOURCE_NOT_FOUND", "Sipariş, sağlayıcı veya bölge bulunamadı.");
    private static CourierOperationException Invalid(string message) => new(400, "VALIDATION_ERROR", message);
    private static CourierOperationException Conflict(string message) => new(409, "DELIVERY_CONFLICT", message);
    private static DeliveryProviderResponse Provider(DeliveryProvider p) => new(p.Id, p.Name, p.IsActive, p.Version);
    private static ServiceAreaResponse Area(ServiceArea a) => new(a.Id, a.Code, a.Name, a.City, a.BoundaryGeoJson, a.IsActive, a.Version);
    private static ProviderCoverageResponse Coverage(DeliveryProviderServiceArea c) => new(c.DeliveryProviderId, c.ServiceAreaId, c.IsActive, c.Version);
    private static DeliveryCreatedResponse DeliveryDto(Delivery d) => new(d.Id, d.OrderId, d.DeliveryProviderId, d.ServiceAreaId, d.Status.ToString(), d.DeliveryFee, d.Currency, d.Version);
    private static string Text(string value, int min = 2)
    {
        var result = value.Trim();
        if (result.Length < min) throw Invalid("Alan boş veya çok kısa olamaz.");
        return result;
    }
    private static ServiceAreaBoundary Boundary(string json)
    {
        try { return ServiceAreaBoundary.Parse(json); }
        catch (ArgumentException ex) { throw Invalid(ex.Message); }
    }
    public async Task<List<DeliveryProviderResponse>> ProvidersAsync(int page, CancellationToken ct) => (await repo.GetProvidersAsync((page - 1) * 50, ct)).Select(Provider).ToList();
    public async Task<List<ServiceAreaResponse>> AreasAsync(int page, CancellationToken ct) => (await repo.GetAreasAsync((page - 1) * 50, ct)).Select(Area).ToList();
    public async Task<List<ProviderCoverageResponse>> CoverageAsync(int id, int page, CancellationToken ct)
    {
        if (await repo.GetProviderAsync(id, ct) == null) throw Missing();
        return (await repo.GetCoveragesAsync(id, (page - 1) * 50, ct)).Select(Coverage).ToList();
    }
    public Task<DeliveryProviderResponse> CreateProviderAsync(SaveDeliveryProviderRequest r, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var provider = new DeliveryProvider { Name = Text(r.Name), IsActive = r.IsActive, CreatedAt = clock.UtcNow };
        repo.AddProvider(provider); await repo.SaveAsync(ct); return Provider(provider);
    }, ct);
    public Task<DeliveryProviderResponse> UpdateProviderAsync(int id, UpdateDeliveryProviderRequest r, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var p = await repo.GetProviderAsync(id, ct) ?? throw Missing();
        if (p.Version != r.ExpectedVersion) throw Conflict("Sağlayıcı değişti; güncel sürümü alın.");
        if (!r.IsActive && await repo.HasOpenDeliveryAsync(id, null, ct)) throw Conflict("Açık teslimatları bulunan sağlayıcı kapatılamaz.");
        p.Name = Text(r.Name); p.IsActive = r.IsActive; p.Version++; return Provider(p);
    }, ct);
    public Task<ServiceAreaResponse> CreateAreaAsync(SaveServiceAreaRequest r, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        Boundary(r.BoundaryGeoJson);
        var area = new ServiceArea { Code = r.Code.ToUpperInvariant(), Name = Text(r.Name), City = Text(r.City), BoundaryGeoJson = r.BoundaryGeoJson, IsActive = r.IsActive, CreatedAt = clock.UtcNow };
        repo.AddArea(area); await repo.SaveAsync(ct); return Area(area);
    }, ct);
    public Task<ServiceAreaResponse> UpdateAreaAsync(int id, UpdateServiceAreaRequest r, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var a = await repo.GetAreaAsync(id, ct) ?? throw Missing();
        if (a.Version != r.ExpectedVersion) throw Conflict("Bölge değişti; güncel sürümü alın.");
        Boundary(r.BoundaryGeoJson);
        if (await repo.HasOpenDeliveryAsync(null, id, ct)) throw Conflict("Açık teslimatlar varken bölge sınırı ve ayarları değiştirilemez.");
        a.Code = r.Code.ToUpperInvariant(); a.Name = Text(r.Name); a.City = Text(r.City);
        a.BoundaryGeoJson = r.BoundaryGeoJson; a.IsActive = r.IsActive; a.Version++; return Area(a);
    }, ct);
    public Task<ProviderCoverageResponse> SetCoverageAsync(int providerId, int areaId, SetProviderCoverageRequest r, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        var provider = await repo.GetProviderAsync(providerId, ct) ?? throw Missing();
        var area = await repo.GetAreaAsync(areaId, ct) ?? throw Missing();
        if (r.IsActive)
        {
            if (!provider.IsActive || !area.IsActive) throw Conflict("Sağlayıcı ve bölge aktif olmalıdır.");
            Boundary(area.BoundaryGeoJson);
        }
        else if (await repo.HasOpenDeliveryAsync(providerId, areaId, ct)) throw Conflict("Açık teslimatı bulunan bölge bağlantısı kapatılamaz.");
        var coverage = await repo.GetCoverageAsync(providerId, areaId, ct);
        if (coverage == null)
        {
            if (r.ExpectedVersion != 0) throw Conflict("Bağlantı bulunamadı; yeni kayıt için sürüm 0 olmalıdır.");
            coverage = new DeliveryProviderServiceArea { DeliveryProviderId = providerId, ServiceAreaId = areaId, IsActive = r.IsActive };
            repo.AddCoverage(coverage);
        }
        else
        {
            if (coverage.Version != r.ExpectedVersion) throw Conflict("Bölge bağlantısı değişti; güncel sürümü alın.");
            coverage.IsActive = r.IsActive; coverage.Version++;
        }
        return Coverage(coverage);
    }, ct);
    public Task<DeliveryCreatedResponse> CreateDeliveryAsync(CreateDeliveryRequest r, int adminId, CancellationToken ct) => repo.InTransactionAsync(async () =>
    {
        if (decimal.Round(r.DeliveryFee, 2) != r.DeliveryFee) throw Invalid("Teslimat bedeli en fazla iki ondalık basamak içerebilir.");
        var existing = await repo.GetDeliveryByOrderAsync(r.OrderId, ct);
        if (existing != null)
        {
            if (existing.DeliveryProviderId != r.DeliveryProviderId || existing.ServiceAreaId != r.ServiceAreaId || existing.DeliveryFee != r.DeliveryFee) throw Conflict("Siparişin teslimat kaydı zaten var ve farklı bilgilerle yeniden oluşturulamaz.");
            return DeliveryDto(existing);
        }
        var order = await repo.GetOrderAsync(r.OrderId, ct) ?? throw Missing();
        if (order.Status is not (OrderStatuses.Accepted or OrderStatuses.Preparing or OrderStatuses.Ready)) throw Conflict("Yalnızca kabul edilmiş, hazırlanan veya hazır sipariş için teslimat oluşturulabilir.");
        var producer = order.ProducerProfile;
        if (!order.Customer.IsActive || !producer.User.IsActive || !producer.IsApproved || producer.VerificationStatus != ProducerVerificationStatuses.Approved) throw Conflict("Müşteri ve üreticinin aktif, üreticinin onaylı olması gerekir.");
        if (!await repo.CoversAreaAsync(r.DeliveryProviderId, r.ServiceAreaId, ct)) throw Conflict("Sağlayıcı seçilen aktif bölgede hizmet vermiyor.");
        var area = await repo.GetAreaAsync(r.ServiceAreaId, ct) ?? throw Missing();
        var boundary = Boundary(area.BoundaryGeoJson);
        if (!boundary.Contains(producer.Latitude, producer.Longitude) || !boundary.Contains(order.DeliveryLatitude, order.DeliveryLongitude)) throw Conflict("Teslim alma ve teslim etme konumları hizmet bölgesi içinde olmalıdır.");
        if (string.IsNullOrWhiteSpace(producer.Address) || string.IsNullOrWhiteSpace(order.DeliveryAddress)) throw Conflict("Teslim alma ve teslim etme adresleri eksik.");
        var delivery = new Delivery
        {
            OrderId = order.Id, DeliveryProviderId = r.DeliveryProviderId, ServiceAreaId = r.ServiceAreaId,
            PickupAddress = producer.Address, PickupLatitude = producer.Latitude, PickupLongitude = producer.Longitude,
            DropoffAddress = order.DeliveryAddress, DropoffLatitude = order.DeliveryLatitude, DropoffLongitude = order.DeliveryLongitude,
            DeliveryFee = r.DeliveryFee, Currency = "TRY", CreatedAt = clock.UtcNow, UpdatedAt = clock.UtcNow
        };
        // Invalidate a producer's concurrent legacy handoff update as well.
        order.StatusVersion++;
        repo.AddDelivery(delivery);
        repo.AddEvent(new DeliveryEvent { Delivery = delivery, ActorUserId = adminId, EventType = "DeliveryCreated", ToStatus = DeliveryStatus.AwaitingAssignment, CreatedAt = clock.UtcNow });
        await repo.SaveAsync(ct); return DeliveryDto(delivery);
    }, ct);
}
