using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Infrastructure;
using HomemadeFood.Api.Interfaces;

namespace HomemadeFood.Api.Services;

public sealed class CourierOfferExpiryWorker(IServiceScopeFactory scopes, ILogger<CourierOfferExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var repo = scope.ServiceProvider.GetRequiredService<ICourierRepository>();
                    var now = scope.ServiceProvider.GetRequiredService<IAppClock>().UtcNow;
                    await repo.InTransactionAsync(async () =>
                    {
                        var expired = await repo.GetExpiredOffersAsync(now, stoppingToken);
                        foreach (var a in expired)
                        {
                            a.Status = DeliveryAssignmentStatus.Expired; a.EndedAt = now; a.Version++;
                            if (a.Delivery.Status == DeliveryStatus.Offered)
                            { a.Delivery.Status = DeliveryStatus.AwaitingAssignment; a.Delivery.Version++; a.Delivery.UpdatedAt = now; }
                            repo.AddEvent(new DeliveryEvent { DeliveryId = a.DeliveryId, EventType = "OfferExpired", FromStatus = DeliveryStatus.Offered, ToStatus = a.Delivery.Status, CreatedAt = now });
                        }
                        return expired.Count;
                    }, stoppingToken);
                }
                catch (CourierOperationException ex) when (ex.StatusCode == 409) { /* Another worker/request won. Recheck next tick. */ }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { logger.LogError(ex, "Courier offer expiry sweep failed; next tick will retry."); }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
