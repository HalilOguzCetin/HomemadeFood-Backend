using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Services
{
    /// <summary>
    /// OrderService'in acilmis READ COMMITTED transaction'i icinde
    /// calisir. Foods satirlari artan ID sirasinda FOR UPDATE
    /// ile kilitlenir. Ayni yemegin ayni gun kapasitesi icin
    /// eszamanli siparisler siraya girer.
    /// </summary>
    public static class FoodCapacityReservation
    {
        public static async Task<Dictionary<int, Food>?> TryValidateAsync(
            AppDbContext dbContext,
            IEnumerable<CartItem> cartItems,
            int producerProfileId,
            DateOnly turkeyDate,
            CancellationToken cancellationToken = default)
        {
            if (dbContext.Database.CurrentTransaction == null)
            {
                throw new InvalidOperationException(
                    "Food capacity validation requires a transaction.");
            }

            var requested = cartItems
                .GroupBy(item => item.FoodId)
                .Select(group => new
                {
                    FoodId = group.Key,
                    Quantity = group.Sum(item => item.Quantity),
                    Items = group.ToList()
                })
                .OrderBy(group => group.FoodId)
                .ToList();

            if (requested.Count == 0)
            {
                return null;
            }

            var lockedFoods = new Dictionary<int, Food>();

            foreach (var group in requested)
            {
                // SELECT ... FOR UPDATE ayni transaction icinde
                // food satirini kilitler. ToListAsync, raw sorguya
                // ek bir LINQ filtresi bindirmez.
                var rows = await dbContext.Foods
                    .FromSqlInterpolated(
                        $"SELECT * FROM `Foods` WHERE `Id` = {group.FoodId} FOR UPDATE")
                    .AsNoTracking()
                    .ToListAsync(cancellationToken);

                var food = rows.SingleOrDefault();

                if (food == null ||
                    food.ProducerProfileId != producerProfileId ||
                    !food.IsAvailable ||
                    food.DailyCapacity <= 0 ||
                    group.Quantity <= 0 ||
                    group.Quantity > food.DailyCapacity ||
                    group.Items.Any(item =>
                        item.Quantity <= 0 ||
                        !string.Equals(
                            item.UnitTypeSnapshot,
                            food.UnitType,
                            StringComparison.Ordinal)))
                {
                    return null;
                }

                var reserved =
                    await FoodCapacityQuery.GetReservedQuantityAsync(
                        dbContext,
                        group.FoodId,
                        turkeyDate,
                        cancellationToken);

                if ((long)reserved + group.Quantity > food.DailyCapacity)
                {
                    return null;
                }

                lockedFoods.Add(group.FoodId, food);
            }

            return lockedFoods;
        }
    }
}
