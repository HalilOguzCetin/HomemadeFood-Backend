using System.ComponentModel.DataAnnotations;

namespace HomemadeFood.Api.DTOs.Courier;

public sealed class CreateCourierRequest
{
    [Range(1, int.MaxValue)] public int UserId { get; set; }
    [Range(1, int.MaxValue)] public int DeliveryProviderId { get; set; }
    [Required, RegularExpression("^(Motorcycle|Car|Bicycle)$")] public string VehicleType { get; set; } = string.Empty;
    [Required, StringLength(20, MinimumLength = 2)] public string VehiclePlate { get; set; } = string.Empty;
    public bool HasThermalBag { get; set; }
    [Required, MinLength(1), MaxLength(20)] public int[] ServiceAreaIds { get; set; } = [];
}

public sealed class ReviewCourierRequest
{
    [Required, RegularExpression("^(Approved|Rejected|Suspended)$")] public string Status { get; set; } = string.Empty;
    [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    [Range(1, int.MaxValue)] public int ExpectedVersion { get; set; }
}

public sealed class UpdateCourierAvailabilityRequest
{
    public bool IsOnline { get; set; }
    public bool IsAvailable { get; set; }
    [Range(1, int.MaxValue)] public int ExpectedVersion { get; set; }
}

public sealed class AssignCourierRequest
{
    [Range(1, int.MaxValue)] public int CourierProfileId { get; set; }
    [Range(1, int.MaxValue)] public int ExpectedDeliveryVersion { get; set; }
    [Range(30, 300)] public int OfferSeconds { get; set; } = 120;
}

public sealed record CourierProfileResponse(int Id, int UserId, int DeliveryProviderId,
    string ApprovalStatus, string VehicleType, string VehiclePlate, bool HasThermalBag, int Version);
public sealed record CourierAvailabilityResponse(int CourierProfileId, bool IsOnline,
    bool IsAvailable, bool HasActiveAssignment, DateTime? LastSeenAt, int Version);
public sealed record CourierAssignmentResponse(long Id, long DeliveryId, int CourierProfileId,
    string Status, DateTime OfferedAt, DateTime ExpiresAt, DateTime? AcceptedAt, string? DeliveryStatus = null);
public sealed record DeliveryDispatchResponse(long Id, int OrderId, int DeliveryProviderId,
    int ServiceAreaId, string Status, string OrderStatus, int Version);
