using HomemadeFood.Api.Constants;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Services
{
    // Öneri, kapasite sorgusu ve kilitli sipariş kontrolü aynı kuralı kullanır.
    public static class FoodCapacityQuery
    {
        public static IQueryable<OrderItem> ReservedItems(
            IQueryable<OrderItem> items, IQueryable<Delivery> deliveries, DateOnly turkeyDate)
        {
            var zoneId = OperatingSystem.IsWindows()
                ? "Turkey Standard Time"
                : "Europe/Istanbul";

            var turkeyZone = TimeZoneInfo
                .FindSystemTimeZoneById(zoneId);

            // Tarihi once Turkiye gun sinirlarina, sonra UTC'ye
            // ceviriyoruz. MySQL'deki zamanlar UTC tutulur.
            var localStart = turkeyDate.ToDateTime(TimeOnly.MinValue);
            var localEnd = turkeyDate.AddDays(1)
                .ToDateTime(TimeOnly.MinValue);

            var utcStart = TimeZoneInfo.ConvertTimeToUtc(
                localStart,
                turkeyZone);
            var utcEnd = TimeZoneInfo.ConvertTimeToUtc(
                localEnd,
                turkeyZone);

            // Teslim alınmadan önce iptal veya ret kapasiteyi serbest bırakır.
            // Kuryeden iade edilen yemek ise zaten üretilmiştir.
            return items
                .Where(item =>
                    ((item.Order.Status != OrderStatuses.Cancelled &&
                      item.Order.Status != OrderStatuses.Rejected) ||
                     deliveries.Any(delivery =>
                         delivery.OrderId == item.OrderId && delivery.PickedUpAt != null)) &&
                    (item.Order.RequestedDeliveryAtUtc ?? item.Order.CreatedAt) >= utcStart &&
                    (item.Order.RequestedDeliveryAtUtc ?? item.Order.CreatedAt) < utcEnd);
        }

        public static async Task<int> GetReservedQuantityAsync(
            AppDbContext dbContext,
            int foodId,
            DateOnly turkeyDate,
            CancellationToken cancellationToken = default)
        {
            return await ReservedItems(dbContext.OrderItems.AsNoTracking(), dbContext.Deliveries, turkeyDate)
                .Where(item => item.FoodId == foodId)
                .SumAsync(item => (int?)item.Quantity, cancellationToken) ?? 0;
        }

        public static async Task<Dictionary<int, int>> GetReservedQuantitiesAsync(
            AppDbContext dbContext,
            IEnumerable<int> foodIds,
            DateOnly turkeyDate,
            CancellationToken cancellationToken = default)
        {
            var ids = foodIds.Distinct().ToArray();

            if (ids.Length == 0)
            {
                return new Dictionary<int, int>();
            }

            var quantities = await ReservedItems(dbContext.OrderItems.AsNoTracking(), dbContext.Deliveries, turkeyDate)
                .Where(item => ids.Contains(item.FoodId))
                .GroupBy(item => item.FoodId)
                .Select(group => new
                {
                    FoodId = group.Key,
                    ReservedQuantity = group.Sum(item => item.Quantity)
                })
                .ToListAsync(cancellationToken);

            return quantities.ToDictionary(
                item => item.FoodId,
                item => item.ReservedQuantity);
        }

    }
}
