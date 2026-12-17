namespace HomemadeFood.Api.Entities;

public class Delivery
{
    public long Id { get; set; }
    public bool IsExternal { get; set; }
    public bool IsDemo { get; set; }
    public string? ExternalReference { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public int DeliveryProviderId { get; set; }
    public DeliveryProvider DeliveryProvider { get; set; } = null!;
    public int ServiceAreaId { get; set; }
    public ServiceArea ServiceArea { get; set; } = null!;
    public long? DeliveryQuoteId { get; set; }
    public DeliveryQuote? DeliveryQuote { get; set; }
    public DeliveryStatus Status { get; set; } = DeliveryStatus.AwaitingAssignment;
    public string PickupAddress { get; set; } = string.Empty;
    public double PickupLatitude { get; set; }
    public double PickupLongitude { get; set; }
    public string DropoffAddress { get; set; } = string.Empty;
    public double DropoffLatitude { get; set; }
    public double DropoffLongitude { get; set; }
    public decimal DeliveryFee { get; set; }
    public string Currency { get; set; } = "TRY";
    // Store only a keyed hash. Codes and verification counters are server-owned.
    public string? PickupCodeHash { get; set; }
    public DateTime? PickupCodeExpiresAt { get; set; }
    public int PickupCodeFailedAttempts { get; set; }
    public string? DropoffCodeHash { get; set; }
    public DateTime? DropoffCodeExpiresAt { get; set; }
    public int DropoffCodeFailedAttempts { get; set; }
    public DateTime? PickedUpAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
