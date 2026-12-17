using System.ComponentModel.DataAnnotations;

namespace HomemadeFood.Api.DTOs.Courier;

public sealed class DeliveryProgressRequest
{
    [Range(1, int.MaxValue)] public int ExpectedVersion { get; set; }
    [RegularExpression("^[0-9]{6}$")] public string? Code { get; set; }
}
public sealed class DeliveryExceptionRequest
{
    [Range(1, int.MaxValue)] public int ExpectedVersion { get; set; }
    [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
}

public sealed record DeliveryDetailsResponse(long Id, int OrderId, string Status, string OrderStatus,
    int Version, string PickupAddress, double PickupLatitude, double PickupLongitude,
    string DropoffAddress, double DropoffLatitude, double DropoffLongitude,
    DateTime? PickedUpAt, DateTime? DeliveredAt,
    string BusinessName, string ProducerPhone, string CustomerPhone, string CustomerNote,
    string PaymentMethod, decimal OrderTotal, IReadOnlyList<DeliveryItemResponse> Items);
public sealed record DeliveryItemResponse(string Name, int Quantity, string UnitType);
public sealed record DeliveryCodeResponse(string Code, DateTime ExpiresAt, string Purpose);
