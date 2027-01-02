using System.ComponentModel.DataAnnotations;
namespace HomemadeFood.Api.DTOs.Support;

public sealed class CreateSupportTicketRequest
{
    public Guid RequestId { get; set; }
    [Required, RegularExpression("^(Customer|Producer)$")] public string Context { get; set; } = "Customer";
    [Required, RegularExpression("^(Order|Delivery|Payment|Account|Other)$")] public string Category { get; set; } = "Other";
    [Required, StringLength(120, MinimumLength = 5)] public string Subject { get; set; } = "";
    [Required, StringLength(2000, MinimumLength = 10)] public string Body { get; set; } = "";
    [Range(1, int.MaxValue)] public int? OrderId { get; set; }
}
public sealed class ReplySupportRequest
{
    public Guid RequestId { get; set; }
    [Range(1,int.MaxValue)] public int ExpectedVersion { get; set; }
    [Required, StringLength(2000, MinimumLength=2)] public string Body { get; set; } = "";
}
public sealed class ChangeSupportStatusRequest
{
    public Guid RequestId { get; set; }
    [Range(1,int.MaxValue)] public int ExpectedVersion { get; set; }
    [Required, RegularExpression("^(Open|InProgress|Resolved|Closed)$")] public string Status { get; set; } = "";
    [Required, StringLength(2000, MinimumLength=10)] public string Body { get; set; } = "";
}
public sealed record SupportTicketSummary(int Id, string Subject, string Category, string Context, int? OrderId,
    string Status, int Version, DateTime CreatedAtUtc, DateTime UpdatedAtUtc, string RequesterName);
public sealed record SupportMessageResponse(int Id, string AuthorKind, string Type, string Body, string? FromStatus, string? ToStatus, DateTime CreatedAtUtc);
public sealed record SupportTicketDetail(SupportTicketSummary Ticket, List<SupportMessageResponse> Messages, bool HasOlderMessages);
public sealed record SupportPage(List<SupportTicketSummary> Items, int Page, bool HasMore);
