using System.Globalization;
using HomemadeFood.Api.Constants;
using HomemadeFood.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Controllers;

[ApiController]
[Route("api/Admin/reports")]
[Authorize(Roles = UserRoles.Admin)]
public sealed class AdminReportsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? from, [FromQuery] string? to)
    {
        if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startDay)
            || !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var endDay)
            || endDay < startDay || endDay == DateOnly.MaxValue || endDay.DayNumber - startDay.DayNumber > 365)
            return BadRequest(new { message = "Geçerli ve en fazla 366 günlük bir tarih aralığı seçin." });

        var start = startDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var endExclusive = endDay.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var orders = db.Orders.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < endExclusive);
        var items = db.OrderItems.AsNoTracking().Where(x => x.Order.CreatedAt >= start && x.Order.CreatedAt < endExclusive);

        var total = await orders.CountAsync();
        var status = await orders.GroupBy(x => x.Status)
            .Select(g => new { name = g.Key, count = g.Count() }).ToListAsync();
        var daily = await orders.GroupBy(x => x.CreatedAt.Date)
            .Select(g => new { date = g.Key, count = g.Count() }).OrderBy(x => x.date).ToListAsync();
        var monthly = daily.GroupBy(x => x.date.ToString("yyyy-MM", CultureInfo.InvariantCulture))
            .Select(g => new { month = g.Key, count = g.Sum(x => x.count) }).OrderBy(x => x.month).ToList();
        var amount = await orders.GroupBy(_ => 1)
            .Select(g => new { sum = g.Sum(x => x.TotalPrice), average = g.Average(x => x.TotalPrice) })
            .FirstOrDefaultAsync();
        var topFoods = await items.GroupBy(x => new { x.FoodId, x.FoodName, x.UnitTypeSnapshot })
            .Select(g => new { foodId = g.Key.FoodId, name = g.Key.FoodName, unitType = g.Key.UnitTypeSnapshot, quantity = g.Sum(x => x.Quantity), orderCount = g.Select(x => x.OrderId).Distinct().Count() })
            .OrderByDescending(x => x.quantity).Take(10).ToListAsync();
        var producers = await orders.GroupBy(x => new { x.ProducerProfileId, x.ProducerProfile.BusinessName })
            .Select(g => new { producerId = g.Key.ProducerProfileId, businessName = g.Key.BusinessName, orderCount = g.Count(), orderAmount = g.Sum(x => x.TotalPrice) })
            .OrderByDescending(x => x.orderCount).Take(10).ToListAsync();
        var producerCities = await orders.GroupBy(x => x.ProducerProfile.City)
            .Select(g => new { city = g.Key, orderCount = g.Count() })
            .OrderByDescending(x => x.orderCount).Take(10).ToListAsync();
        var applications = await db.ProducerProfiles.AsNoTracking().GroupBy(x => x.VerificationStatus)
            .Select(g => new { name = g.Key, count = g.Count() }).ToListAsync();
        var categories = await db.Categories.AsNoTracking()
            .Select(x => new { id = x.Id, name = x.Name, isActive = x.IsActive, foodCount = x.Foods.Count() })
            .OrderBy(x => x.name).ToListAsync();

        int Count(string name) => status.FirstOrDefault(x => x.name == name)?.count ?? 0;
        var cancelled = Count(OrderStatuses.Cancelled);
        var rejected = Count(OrderStatuses.Rejected);
        return Ok(new { success = true, data = new {
            from = startDay.ToString("yyyy-MM-dd"), to = endDay.ToString("yyyy-MM-dd"), totalOrders = total,
            activeOrders = total - Count(OrderStatuses.Delivered) - cancelled - rejected,
            completedOrders = Count(OrderStatuses.Delivered), cancelledOrders = cancelled, rejectedOrders = rejected,
            cancellationRate = total == 0 ? 0m : Math.Round(100m * cancelled / total, 2),
            rejectionRate = total == 0 ? 0m : Math.Round(100m * rejected / total, 2),
            orderAmountTotal = amount?.sum ?? 0m, orderAmountAverage = amount?.average ?? 0m,
            totalProducers = applications.Sum(x => x.count), applicationStatuses = applications,
            orderStatuses = status, dailyOrders = daily, monthlyOrders = monthly, topFoods, producers,
            producerCities, categories,
            regionNote = "Müşteri bölgesi kayıtlı değil; şehir dağılımı üreticinin kayıtlı şehrine göredir.",
            amountNote = "Sipariş tutarları tahsilat veya net gelir değildir."
        } });
    }
}
