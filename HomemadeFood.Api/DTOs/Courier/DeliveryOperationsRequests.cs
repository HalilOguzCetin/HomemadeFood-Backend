using System.ComponentModel.DataAnnotations;

namespace HomemadeFood.Api.DTOs.Courier;

public class SaveDeliveryProviderRequest
{
    [Required, StringLength(150, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}
public sealed class UpdateDeliveryProviderRequest : SaveDeliveryProviderRequest
{
    [Range(1, int.MaxValue)] public int ExpectedVersion { get; set; }
}
public class SaveServiceAreaRequest
{
    [Required, StringLength(50), RegularExpression("^[A-Za-z0-9_-]{2,50}$")] public string Code { get; set; } = string.Empty;
    [Required, StringLength(150, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 2)] public string City { get; set; } = string.Empty;
    // First release accepts one simple GeoJSON Polygon, without holes.
    // Each coordinate is [longitude, latitude]; the first/last point must match.
    [Required, StringLength(20000)] public string BoundaryGeoJson { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}
public sealed class UpdateServiceAreaRequest : SaveServiceAreaRequest
{
    [Range(1, int.MaxValue)] public int ExpectedVersion { get; set; }
}
public sealed class SetProviderCoverageRequest
{
    public bool IsActive { get; set; }
    // 0 creates a new relationship; subsequent updates require its current version.
    [Range(0, int.MaxValue)] public int ExpectedVersion { get; set; }
}
public sealed class CreateDeliveryRequest
{
    [Range(1, int.MaxValue)] public int OrderId { get; set; }
    [Range(1, int.MaxValue)] public int DeliveryProviderId { get; set; }
    [Range(1, int.MaxValue)] public int ServiceAreaId { get; set; }
    [Range(typeof(decimal), "0", "1000000")] public decimal DeliveryFee { get; set; }
    // This is an admin-recorded operational fee, not a customer checkout charge.
}
public sealed record DeliveryProviderResponse(int Id, string Name, bool IsActive, int Version);
public sealed record ServiceAreaResponse(int Id, string Code, string Name, string City,
    string BoundaryGeoJson, bool IsActive, int Version);
public sealed record ProviderCoverageResponse(int DeliveryProviderId, int ServiceAreaId, bool IsActive, int Version);
public sealed record DeliveryCreatedResponse(long Id, int OrderId, int DeliveryProviderId,
    int ServiceAreaId, string Status, decimal DeliveryFee, string Currency, int Version);
