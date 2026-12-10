namespace HomemadeFood.Api.Entities;

public class DeliveryEvent
{
    public long Id { get; set; }
    public long DeliveryId { get; set; }
    public Delivery Delivery { get; set; } = null!;
    public int? ActorUserId { get; set; }
    public User? ActorUser { get; set; }
    public string EventType { get; set; } = string.Empty;
    public DeliveryStatus? FromStatus { get; set; }
    public DeliveryStatus? ToStatus { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
