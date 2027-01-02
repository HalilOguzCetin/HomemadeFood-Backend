using HomemadeFood.Api.DTOs.Support;
namespace HomemadeFood.Api.Interfaces;
public interface ISupportService
{
    Task<SupportPage> ListAsync(int actor, bool admin, int page, string? status, string? context, CancellationToken ct);
    Task<SupportTicketDetail> GetAsync(int id, int actor, bool admin, int? beforeMessageId, CancellationToken ct);
    Task<(SupportTicketDetail Detail, bool Created)> CreateAsync(int actor, CreateSupportTicketRequest request, CancellationToken ct);
    Task<SupportTicketDetail> ReplyAsync(int id, int actor, bool admin, ReplySupportRequest request, CancellationToken ct);
    Task<SupportTicketDetail> ChangeStatusAsync(int id, int actor, ChangeSupportStatusRequest request, CancellationToken ct);
}
