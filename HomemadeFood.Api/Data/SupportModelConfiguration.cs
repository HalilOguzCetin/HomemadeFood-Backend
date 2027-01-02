using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;
namespace HomemadeFood.Api.Data;

internal static class SupportModelConfiguration
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<SupportTicket>(e => {
            e.Property(x => x.Context).HasMaxLength(16).IsRequired();
            e.Property(x => x.Category).HasMaxLength(24).IsRequired();
            e.Property(x => x.Subject).HasMaxLength(120).IsRequired();
            e.Property(x => x.Status).HasMaxLength(16).IsRequired();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.OwnerUserId, x.RequestId }).IsUnique();
            e.HasIndex(x => new { x.OwnerUserId, x.UpdatedAtUtc, x.Id });
            e.HasIndex(x => new { x.Status, x.UpdatedAtUtc, x.Id });
            e.HasOne(x => x.OwnerUser).WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SupportMessage>(e => {
            e.Property(x => x.AuthorKind).HasMaxLength(16).IsRequired();
            e.Property(x => x.Type).HasMaxLength(24).IsRequired();
            e.Property(x => x.Body).HasMaxLength(2000).IsRequired();
            e.Property(x => x.FromStatus).HasMaxLength(16);
            e.Property(x => x.ToStatus).HasMaxLength(16);
            e.HasIndex(x => new { x.TicketId, x.RequestId }).IsUnique();
            e.HasIndex(x => new { x.TicketId, x.Id });
            e.HasIndex(x => new { x.AuthorUserId, x.CreatedAtUtc });
            e.HasOne(x => x.Ticket).WithMany(x => x.Messages).HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AuthorUser).WithMany().HasForeignKey(x => x.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
