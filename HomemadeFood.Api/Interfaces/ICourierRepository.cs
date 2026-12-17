using HomemadeFood.Api.Entities;

namespace HomemadeFood.Api.Interfaces;

public interface ICourierRepository
{
    Task<T> InTransactionAsync<T>(Func<Task<T>> operation, CancellationToken ct);
    Task<bool> ActiveUserExistsAsync(int userId, CancellationToken ct);
    Task<DeliveryProvider?> GetProviderAsync(int id, CancellationToken ct);
    Task<List<DeliveryProvider>> GetProvidersAsync(int skip, CancellationToken ct);
    Task<ServiceArea?> GetAreaAsync(int id, CancellationToken ct);
    Task<List<ServiceArea>> GetAreasAsync(int skip, CancellationToken ct);
    Task<DeliveryProviderServiceArea?> GetCoverageAsync(int providerId, int areaId, CancellationToken ct);
    Task<List<DeliveryProviderServiceArea>> GetCoveragesAsync(int providerId, int skip, CancellationToken ct);
    Task<bool> HasOpenDeliveryAsync(int? providerId, int? areaId, CancellationToken ct);
    Task<Order?> GetOrderAsync(int id, CancellationToken ct);
    Task<Delivery?> GetDeliveryByOrderAsync(int orderId, CancellationToken ct);
    void AddProvider(DeliveryProvider provider);
    void AddArea(ServiceArea area);
    void AddCoverage(DeliveryProviderServiceArea coverage);
    void AddDelivery(Delivery delivery);
    Task<CourierProfile?> GetProfileAsync(int id, CancellationToken ct);
    Task<CourierProfile?> GetProfileByUserAsync(int userId, CancellationToken ct);
    Task<List<CourierProfile>> GetProfilesAsync(int skip, int take, CancellationToken ct);
    Task<bool> CoversAreaAsync(int providerId, int areaId, CancellationToken ct);
    Task<bool> CourierCoversAreaAsync(int courierId, int areaId, CancellationToken ct);
    Task<bool> HasEnabledAreaAsync(int courierId, int providerId, CancellationToken ct);
    Task<CourierAvailability?> GetAvailabilityAsync(int courierId, CancellationToken ct);
    Task<Delivery?> GetDeliveryAsync(long id, CancellationToken ct);
    Task<List<Delivery>> GetDeliveriesAsync(int skip, CancellationToken ct);
    Task<DeliveryAssignment?> GetAssignmentAsync(long id, CancellationToken ct);
    Task<List<DeliveryAssignment>> GetActiveAssignmentsAsync(int courierId, long? deliveryId, CancellationToken ct);
    Task<List<DeliveryAssignment>> GetMyAssignmentsAsync(int courierId, CancellationToken ct);
    Task<List<DeliveryAssignment>> GetExpiredOffersAsync(DateTime now, CancellationToken ct);
    void AddProfile(CourierProfile profile, int[] areaIds);
    void AddAssignment(DeliveryAssignment assignment);
    void AddEvent(DeliveryEvent deliveryEvent);
    Task SaveAsync(CancellationToken ct);
}
