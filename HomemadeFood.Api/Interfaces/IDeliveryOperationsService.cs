using HomemadeFood.Api.DTOs.Courier;

namespace HomemadeFood.Api.Interfaces;

public interface IDeliveryOperationsService
{
    Task<List<DeliveryProviderResponse>> ProvidersAsync(int page, CancellationToken ct);
    Task<DeliveryProviderResponse> CreateProviderAsync(SaveDeliveryProviderRequest request, CancellationToken ct);
    Task<DeliveryProviderResponse> UpdateProviderAsync(int id, UpdateDeliveryProviderRequest request, CancellationToken ct);
    Task<List<ServiceAreaResponse>> AreasAsync(int page, CancellationToken ct);
    Task<ServiceAreaResponse> CreateAreaAsync(SaveServiceAreaRequest request, CancellationToken ct);
    Task<ServiceAreaResponse> UpdateAreaAsync(int id, UpdateServiceAreaRequest request, CancellationToken ct);
    Task<List<ProviderCoverageResponse>> CoverageAsync(int providerId, int page, CancellationToken ct);
    Task<ProviderCoverageResponse> SetCoverageAsync(int providerId, int areaId, SetProviderCoverageRequest request, CancellationToken ct);
    Task<DeliveryCreatedResponse> CreateDeliveryAsync(CreateDeliveryRequest request, int adminId, CancellationToken ct);
}
