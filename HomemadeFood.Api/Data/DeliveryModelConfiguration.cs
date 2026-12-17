using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Data;

internal static class DeliveryModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<DeliveryProvider>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        model.Entity<ServiceArea>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.City).HasMaxLength(100).IsRequired();
            e.Property(x => x.BoundaryGeoJson).IsRequired();
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        model.Entity<DeliveryProviderServiceArea>(e =>
        {
            e.HasKey(x => new { x.DeliveryProviderId, x.ServiceAreaId });
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.DeliveryProvider).WithMany().HasForeignKey(x => x.DeliveryProviderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ServiceArea).WithMany().HasForeignKey(x => x.ServiceAreaId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CourierProfile>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne(x => x.User).WithOne().HasForeignKey<CourierProfile>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DeliveryProvider).WithMany().HasForeignKey(x => x.DeliveryProviderId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.VehicleType).HasMaxLength(30).IsRequired();
            e.Property(x => x.VehiclePlate).HasMaxLength(20).IsRequired();
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        model.Entity<CourierServiceArea>(e =>
        {
            e.HasKey(x => new { x.CourierProfileId, x.ServiceAreaId });
            e.HasOne(x => x.CourierProfile).WithMany().HasForeignKey(x => x.CourierProfileId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ServiceArea).WithMany().HasForeignKey(x => x.ServiceAreaId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CourierAvailability>(e =>
        {
            e.HasKey(x => x.CourierProfileId);
            e.HasOne(x => x.CourierProfile).WithOne().HasForeignKey<CourierAvailability>(x => x.CourierProfileId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        model.Entity<DeliveryQuote>(e =>
        {
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ProducerProfile).WithMany().HasForeignKey(x => x.ProducerProfileId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DeliveryProvider).WithMany().HasForeignKey(x => x.DeliveryProviderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ServiceArea).WithMany().HasForeignKey(x => x.ServiceAreaId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.DeliveryFee).HasPrecision(18, 2);
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.TariffVersion).HasMaxLength(50).IsRequired();
            e.HasIndex(x => new { x.CustomerId, x.ExpiresAt });
            e.ToTable(t => t.HasCheckConstraint("CK_DeliveryQuotes_Fee", "`DeliveryFee` >= 0"));
        });
        model.Entity<Delivery>(e =>
        {
            e.HasOne(x => x.Order).WithOne().HasForeignKey<Delivery>(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DeliveryProvider).WithMany().HasForeignKey(x => x.DeliveryProviderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ServiceArea).WithMany().HasForeignKey(x => x.ServiceAreaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DeliveryQuote).WithOne().HasForeignKey<Delivery>(x => x.DeliveryQuoteId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.PickupAddress).HasMaxLength(500).IsRequired();
            e.Property(x => x.DropoffAddress).HasMaxLength(500).IsRequired();
            e.Property(x => x.DeliveryFee).HasPrecision(18, 2);
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.ExternalReference).HasMaxLength(100);
            e.Property(x => x.PickupCodeHash).HasMaxLength(128);
            e.Property(x => x.DropoffCodeHash).HasMaxLength(128);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.ServiceAreaId, x.Status, x.CreatedAt });
            e.ToTable(t => t.HasCheckConstraint("CK_Deliveries_FeeAndAttempts", "`DeliveryFee` >= 0 AND `PickupCodeFailedAttempts` >= 0 AND `DropoffCodeFailedAttempts` >= 0"));
        });
        model.Entity<DeliveryAssignment>(e =>
        {
            e.HasOne(x => x.Delivery).WithMany().HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CourierProfile).WithMany().HasForeignKey(x => x.CourierProfileId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AssignedByUser).WithMany().HasForeignKey(x => x.AssignedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.ActiveDeliveryId).HasComputedColumnSql("CASE WHEN `Status` IN (0, 1) THEN `DeliveryId` ELSE NULL END", stored: true);
            e.Property(x => x.ActiveCourierProfileId).HasComputedColumnSql("CASE WHEN `Status` IN (0, 1) THEN `CourierProfileId` ELSE NULL END", stored: true);
            e.HasIndex(x => x.ActiveDeliveryId).IsUnique();
            e.HasIndex(x => x.ActiveCourierProfileId).IsUnique();
            e.HasIndex(x => new { x.DeliveryId, x.OfferedAt });
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        model.Entity<DeliveryEvent>(e =>
        {
            e.HasOne(x => x.Delivery).WithMany().HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ActorUser).WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.EventType).HasMaxLength(60).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasIndex(x => new { x.DeliveryId, x.CreatedAt, x.Id });
        });
    }
}
