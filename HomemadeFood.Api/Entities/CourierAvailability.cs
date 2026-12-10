namespace HomemadeFood.Api.Entities;

public class CourierAvailability
{
    public int CourierProfileId { get; set; }
    public CourierProfile CourierProfile { get; set; } = null!;
    public bool IsOnline { get; set; }
    public bool IsAvailable { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public int Version { get; set; } = 1;
}
