namespace HomemadeFood.Api.Entities;

public class CourierServiceArea
{
    public int CourierProfileId { get; set; }
    public CourierProfile CourierProfile { get; set; } = null!;
    public int ServiceAreaId { get; set; }
    public ServiceArea ServiceArea { get; set; } = null!;
    public bool IsActive { get; set; } = false;
}
