namespace HomemadeFood.Api.Entities;

public class DeliveryProviderServiceArea
{
    public int DeliveryProviderId { get; set; }
    public DeliveryProvider DeliveryProvider { get; set; } = null!;
    public int ServiceAreaId { get; set; }
    public ServiceArea ServiceArea { get; set; } = null!;
    public bool IsActive { get; set; } = false;
    public int Version { get; set; } = 1;
}
