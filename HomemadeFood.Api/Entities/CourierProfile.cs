namespace HomemadeFood.Api.Entities;

public class CourierProfile
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int DeliveryProviderId { get; set; }
    public DeliveryProvider DeliveryProvider { get; set; } = null!;
    public CourierApprovalStatus ApprovalStatus { get; set; } = CourierApprovalStatus.Pending;
    public string VehicleType { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public bool HasThermalBag { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
