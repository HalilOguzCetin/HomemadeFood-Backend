using HomemadeFood.Api.DTOs.Courier;

namespace HomemadeFood.Api.Interfaces;

public interface ICourierService
{
    Task<CourierAvailabilityResponse> HeartbeatAsync(int userId, CancellationToken ct);
    Task<CourierProfileResponse> CreateAsync(CreateCourierRequest request, int adminId, CancellationToken ct);
    Task<List<CourierProfileResponse>> ListAsync(int page, CancellationToken ct);
    Task<CourierProfileResponse> ReviewAsync(int id, ReviewCourierRequest request, int adminId, CancellationToken ct);
    Task<CourierAvailabilityResponse> GetMyAvailabilityAsync(int userId, CancellationToken ct);
    Task<CourierAvailabilityResponse> UpdateMyAvailabilityAsync(int userId, UpdateCourierAvailabilityRequest request, CancellationToken ct);
    Task<CourierAssignmentResponse> AssignAsync(long deliveryId, AssignCourierRequest request, int adminId, CancellationToken ct);
    Task<List<DeliveryDispatchResponse>> ListDeliveriesAsync(int page, CancellationToken ct);
    Task<List<CourierAssignmentResponse>> GetMyAssignmentsAsync(int userId, CancellationToken ct);
    Task<CourierAssignmentResponse> RespondAsync(long assignmentId, int userId, bool accept, CancellationToken ct);
}
