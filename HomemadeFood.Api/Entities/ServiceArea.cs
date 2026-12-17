namespace HomemadeFood.Api.Entities;

public class ServiceArea
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    // Geographic coverage must be validated before enabling a service area.
    public string BoundaryGeoJson { get; set; } = string.Empty;
    public bool IsActive { get; set; } = false;
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
