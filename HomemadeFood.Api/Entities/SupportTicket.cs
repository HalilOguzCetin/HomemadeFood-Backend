namespace HomemadeFood.Api.Entities;

public sealed class SupportTicket
{
    public int Id { get; set; }
    public int OwnerUserId { get; set; }
    public User OwnerUser { get; set; } = null!;
    public int? OrderId { get; set; }
    public Order? Order { get; set; }
    public Guid RequestId { get; set; }
    public string Context { get; set; } = "Customer";
    public string Category { get; set; } = "Other";
    public string Subject { get; set; } = "";
    public string Status { get; set; } = "Open";
    public int Version { get; set; } = 1;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<SupportMessage> Messages { get; set; } = new List<SupportMessage>();
}

public sealed class SupportMessage
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public SupportTicket Ticket { get; set; } = null!;
    public int AuthorUserId { get; set; }
    public User AuthorUser { get; set; } = null!;
    public Guid RequestId { get; set; }
    public string AuthorKind { get; set; } = "Requester";
    public string Type { get; set; } = "Reply";
    public string Body { get; set; } = "";
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
