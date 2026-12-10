namespace HomemadeFood.Api.Entities;

public class DeliveryQuote
{
    public long Id { get; set; }
    public int CustomerId { get; set; }
    public User Customer { get; set; } = null!;
    public int ProducerProfileId { get; set; }
    public ProducerProfile ProducerProfile { get; set; } = null!;
    public int DeliveryProviderId { get; set; }
    public DeliveryProvider DeliveryProvider { get; set; } = null!;
    public int ServiceAreaId { get; set; }
    public ServiceArea ServiceArea { get; set; } = null!;
    public double PickupLatitude { get; set; }
    public double PickupLongitude { get; set; }
    public double DropoffLatitude { get; set; }
    public double DropoffLongitude { get; set; }
    public decimal DeliveryFee { get; set; }
    public string Currency { get; set; } = "TRY";
    public string TariffVersion { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
}
