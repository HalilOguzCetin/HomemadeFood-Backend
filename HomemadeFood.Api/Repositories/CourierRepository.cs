using System.Data;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Infrastructure;
using HomemadeFood.Api.Interfaces;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace HomemadeFood.Api.Repositories;

public sealed class CourierRepository(AppDbContext db) : ICourierRepository
{
    public async Task<T> InTransactionAsync<T>(Func<Task<T>> operation, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var result = await operation();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict();
        }
        catch (Exception ex) when (IsWriteConflict(ex))
        {
            throw Conflict();
        }
    }

    private static bool IsWriteConflict(Exception ex)
    {
        // EF's execution strategy can wrap a MySQL deadlock more than once.
        for (Exception? current = ex; current != null; current = current.InnerException)
            if (current is MySqlException { Number: 1062 or 1205 or 1213 }) return true;
        return false;
    }
    private static CourierOperationException Conflict() => new(409, "COURIER_CONFLICT", "Kayıt başka bir işlemle değişti veya aktif görev zaten var. Listeyi yenileyin.");
    public Task<bool> ActiveUserExistsAsync(int id, CancellationToken ct) => db.Users.AnyAsync(x => x.Id == id && x.IsActive, ct);
    public Task<DeliveryProvider?> GetProviderAsync(int id, CancellationToken ct) => db.DeliveryProviders.SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<List<DeliveryProvider>> GetProvidersAsync(int skip, CancellationToken ct) => db.DeliveryProviders.AsNoTracking().OrderBy(x => x.Id).Skip(skip).Take(50).ToListAsync(ct);
    public Task<ServiceArea?> GetAreaAsync(int id, CancellationToken ct) => db.ServiceAreas.SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<List<ServiceArea>> GetAreasAsync(int skip, CancellationToken ct) => db.ServiceAreas.AsNoTracking().OrderBy(x => x.Id).Skip(skip).Take(50).ToListAsync(ct);
    public Task<DeliveryProviderServiceArea?> GetCoverageAsync(int provider, int area, CancellationToken ct) => db.DeliveryProviderServiceAreas.SingleOrDefaultAsync(x => x.DeliveryProviderId == provider && x.ServiceAreaId == area, ct);
    public Task<List<DeliveryProviderServiceArea>> GetCoveragesAsync(int provider, int skip, CancellationToken ct) => db.DeliveryProviderServiceAreas.AsNoTracking().Where(x => x.DeliveryProviderId == provider).OrderBy(x => x.ServiceAreaId).Skip(skip).Take(50).ToListAsync(ct);
    public Task<bool> HasOpenDeliveryAsync(int? provider, int? area, CancellationToken ct) => db.Deliveries.AnyAsync(x => (provider == null || x.DeliveryProviderId == provider) && (area == null || x.ServiceAreaId == area) && x.Status != DeliveryStatus.Delivered && x.Status != DeliveryStatus.Failed && x.Status != DeliveryStatus.Cancelled && x.Status != DeliveryStatus.Returned, ct);
    public Task<Order?> GetOrderAsync(int id, CancellationToken ct) => db.Orders.Include(x => x.ProducerProfile).ThenInclude(x => x.User).Include(x => x.Customer).Include(x => x.OrderItems).SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<Delivery?> GetDeliveryByOrderAsync(int order, CancellationToken ct) => db.Deliveries.SingleOrDefaultAsync(x => x.OrderId == order, ct);
    public void AddProvider(DeliveryProvider provider) => db.DeliveryProviders.Add(provider);
    public void AddArea(ServiceArea area) => db.ServiceAreas.Add(area);
    public void AddCoverage(DeliveryProviderServiceArea coverage) => db.DeliveryProviderServiceAreas.Add(coverage);
    public void AddDelivery(Delivery delivery) => db.Deliveries.Add(delivery);
    public Task<CourierProfile?> GetProfileAsync(int id, CancellationToken ct) => db.CourierProfiles.Include(x => x.User).SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<CourierProfile?> GetProfileByUserAsync(int id, CancellationToken ct) => db.CourierProfiles.Include(x => x.User).SingleOrDefaultAsync(x => x.UserId == id, ct);
    public Task<List<CourierProfile>> GetProfilesAsync(int skip, int take, CancellationToken ct) => db.CourierProfiles.AsNoTracking().OrderBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    public Task<bool> CoversAreaAsync(int provider, int area, CancellationToken ct) => db.DeliveryProviderServiceAreas.AnyAsync(x => x.DeliveryProviderId == provider && x.ServiceAreaId == area && x.IsActive && x.ServiceArea.IsActive && x.DeliveryProvider.IsActive, ct);
    public Task<bool> CourierCoversAreaAsync(int courier, int area, CancellationToken ct) => db.CourierServiceAreas.AnyAsync(x => x.CourierProfileId == courier && x.ServiceAreaId == area && x.IsActive && x.ServiceArea.IsActive, ct);
    public Task<bool> HasEnabledAreaAsync(int courier, int provider, CancellationToken ct) => db.CourierServiceAreas.AnyAsync(x => x.CourierProfileId == courier && x.IsActive && x.ServiceArea.IsActive && db.DeliveryProviderServiceAreas.Any(p => p.DeliveryProviderId == provider && p.ServiceAreaId == x.ServiceAreaId && p.IsActive && p.DeliveryProvider.IsActive), ct);
    public Task<CourierAvailability?> GetAvailabilityAsync(int courier, CancellationToken ct) => db.CourierAvailabilities.SingleOrDefaultAsync(x => x.CourierProfileId == courier, ct);
    public Task<Delivery?> GetDeliveryAsync(long id, CancellationToken ct) => db.Deliveries.Include(x => x.Order).ThenInclude(x => x.Customer).Include(x => x.Order).ThenInclude(x => x.ProducerProfile).ThenInclude(x => x.User).Include(x => x.Order).ThenInclude(x => x.OrderItems).SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<List<Delivery>> GetDeliveriesAsync(int skip, CancellationToken ct) => db.Deliveries.AsNoTracking().Include(x => x.Order).OrderByDescending(x => x.Id).Skip(skip).Take(50).ToListAsync(ct);
    public Task<DeliveryAssignment?> GetAssignmentAsync(long id, CancellationToken ct) => db.DeliveryAssignments.Include(x => x.Delivery).ThenInclude(x => x.Order).ThenInclude(x => x.Customer).Include(x => x.Delivery).ThenInclude(x => x.Order).ThenInclude(x => x.ProducerProfile).ThenInclude(x => x.User).Include(x => x.Delivery).ThenInclude(x => x.Order).ThenInclude(x => x.OrderItems).SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<List<DeliveryAssignment>> GetActiveAssignmentsAsync(int courier, long? delivery, CancellationToken ct) => db.DeliveryAssignments.Include(x => x.Delivery).Where(x => (x.CourierProfileId == courier || (delivery != null && x.DeliveryId == delivery)) && (x.Status == DeliveryAssignmentStatus.Offered || x.Status == DeliveryAssignmentStatus.Accepted)).ToListAsync(ct);
    public Task<List<DeliveryAssignment>> GetMyAssignmentsAsync(int courier, CancellationToken ct) => db.DeliveryAssignments.AsNoTracking().Include(x => x.Delivery).Where(x => x.CourierProfileId == courier).OrderByDescending(x => x.Id).Take(50).ToListAsync(ct);
    public Task<List<DeliveryAssignment>> GetExpiredOffersAsync(DateTime now, CancellationToken ct) => db.DeliveryAssignments.Include(x => x.Delivery).Where(x => x.Status == DeliveryAssignmentStatus.Offered && x.ExpiresAt <= now).OrderBy(x => x.ExpiresAt).Take(100).ToListAsync(ct);
    public void AddProfile(CourierProfile profile, int[] areas)
    {
        db.CourierProfiles.Add(profile);
        db.CourierAvailabilities.Add(new CourierAvailability { CourierProfile = profile });
        foreach (var area in areas) db.CourierServiceAreas.Add(new CourierServiceArea { CourierProfile = profile, ServiceAreaId = area, IsActive = true });
    }
    public void AddAssignment(DeliveryAssignment assignment) => db.DeliveryAssignments.Add(assignment);
    public void AddEvent(DeliveryEvent evt) => db.DeliveryEvents.Add(evt);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
