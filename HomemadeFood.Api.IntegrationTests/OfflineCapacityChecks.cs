using HomemadeFood.Api.Constants;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.DTOs.Admin;
using HomemadeFood.Api.DTOs.ProducerOrder;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Services;
using Microsoft.EntityFrameworkCore;
using System.Reflection;

internal static class OfflineCapacityChecks
{
    // No credentials, server discovery or database execution.
    public static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine($"PASS {name}");
        }

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql("Server=offline.invalid", new MySqlServerVersion(new Version(8, 0, 0))).Options;
        using var db = new AppDbContext(options);
        Check(!db.Database.HasPendingModelChanges(), "EF model matches the merged snapshot");
        var producer = db.Model.FindEntityType(typeof(ProducerProfile))!;
        Check(producer.FindProperty("CapacityVersion")?.IsConcurrencyToken == true &&
              new[] { "DailyCapacity", "CapacityDate", "RemainingCapacity" }
                  .All(name => producer.FindProperty(name) == null), "Producer capacity schema");
        Check(db.Model.FindEntityType(typeof(Food))!.FindProperty("DailyCapacity") != null &&
              db.Model.FindEntityType(typeof(Order))!.FindProperty("RequestedDeliveryAtUtc")?.IsNullable == true,
              "Food limit and optional UTC delivery");

        var mapProducerOrder = typeof(ProducerOrderService).GetMethod(
            "MapToResponse", BindingFlags.NonPublic | BindingFlags.Static)!;
        var producerOrder = new Order
        {
            Customer = new User { FullName = "Test Customer" },
            RequestedDeliveryAtUtc = new DateTime(2026, 12, 23, 21, 0, 0, DateTimeKind.Unspecified),
            OrderItems = new List<OrderItem> { new() { FoodName = "Test Food", Quantity = 7, UnitTypeSnapshot = "Tray" } }
        };
        ProducerOrderResponse MapProducerOrder() => (ProducerOrderResponse)mapProducerOrder.Invoke(
            null, new object?[] { producerOrder, false })!;
        var scheduledProducerOrder = MapProducerOrder();
        Check(scheduledProducerOrder.RequestedDeliveryAtUtc?.Kind == DateTimeKind.Utc &&
              scheduledProducerOrder.RequestedDeliveryAtUtc.Value == producerOrder.RequestedDeliveryAtUtc &&
              scheduledProducerOrder.Items.Single().UnitType == "Tray",
              "Producer response preserves UTC scheduled delivery and item unit snapshot");
        producerOrder.RequestedDeliveryAtUtc = null;
        Check(MapProducerOrder().RequestedDeliveryAtUtc == null,
              "Unscheduled producer order has no planned delivery time");

        var adminOrder = new Order
        {
            Customer = new User { FullName = "Test Customer" },
            ProducerProfile = new ProducerProfile { BusinessName = "Test Kitchen" },
            RequestedDeliveryAtUtc = new DateTime(2026, 12, 23, 21, 0, 0, DateTimeKind.Unspecified),
            OrderItems = new List<OrderItem> { new() { FoodName = "Test Food", Quantity = 7, UnitTypeSnapshot = "Tray" } }
        };
        var mapAdminList = typeof(AdminService).GetMethod("MapOrderListItem", BindingFlags.NonPublic | BindingFlags.Static)!;
        var mapAdminDetail = typeof(AdminService).GetMethod("MapOrderDetail", BindingFlags.NonPublic | BindingFlags.Static)!;
        AdminOrderListItemResponse AdminList() => (AdminOrderListItemResponse)mapAdminList.Invoke(null, new object[] { adminOrder })!;
        AdminOrderDetailResponse AdminDetail() => (AdminOrderDetailResponse)mapAdminDetail.Invoke(null, new object[] { adminOrder })!;
        Check(AdminList().RequestedDeliveryAtUtc?.Kind == DateTimeKind.Utc &&
              AdminDetail().RequestedDeliveryAtUtc?.Kind == DateTimeKind.Utc &&
              AdminDetail().Items.Single().UnitTypeSnapshot == "Tray",
              "Admin order responses preserve UTC delivery and item unit snapshot");
        adminOrder.RequestedDeliveryAtUtc = null;
        Check(AdminList().RequestedDeliveryAtUtc == null && AdminDetail().RequestedDeliveryAtUtc == null,
              "Unscheduled admin order has no planned delivery time");

        var day = new DateOnly(2026, 12, 24);
        var start = new DateTime(2026, 12, 23, 21, 0, 0, DateTimeKind.Utc);
        var end = start.AddDays(1);
        OrderItem Item(int id, DateTime created, DateTime? requested = null, string status = OrderStatuses.Pending)
            => new() { OrderId = id, FoodId = 12, Quantity = 2, Order = new Order
                { Id = id, CreatedAt = created, RequestedDeliveryAtUtc = requested, Status = status } };
        var items = new[] {
            Item(1, start), Item(2, start.AddSeconds(-1), start), Item(3, start, end),
            Item(4, start, status: OrderStatuses.Cancelled), Item(5, start, status: OrderStatuses.Rejected),
            Item(6, start, status: OrderStatuses.Cancelled), Item(7, end.AddSeconds(-1), status: OrderStatuses.Delivered)
        }.AsQueryable();
        var deliveries = new[] { new Delivery { OrderId = 4 }, new Delivery { OrderId = 6, PickedUpAt = start } };
        var reserved = FoodCapacityQuery.ReservedItems(items, deliveries.AsQueryable(), day).ToList();
        Check(reserved.Select(x => x.OrderId).SequenceEqual(new[] { 1, 2, 6, 7 }),
              "Turkey midnight, scheduled orders, cancellations, rejection and return after pickup");
        Check(FoodCapacityQuery.ReservedItems(items, deliveries.AsQueryable(), day.AddDays(1))
              .Single().OrderId == 3, "Scheduled item counted only on requested day");

        var query = FoodCapacityQuery.ReservedItems(db.OrderItems, db.Deliveries, day);
        var ids = new[] { 12, 20 };
        var sql = query.Where(x => ids.Contains(x.FoodId)).GroupBy(x => x.FoodId)
            .Select(g => new { Id = g.Key, Total = g.Sum(x => x.Quantity) }).ToQueryString();
        Check(sql.Contains("PickedUpAt") && sql.Contains("RequestedDeliveryAtUtc") &&
              sql.Contains("GROUP BY"), "Pomelo translates grouped recommendation query");
        Check(query.Where(x => x.FoodId == 12).ToQueryString().Contains("PickedUpAt"),
              "Pomelo translates single food lookup");
    }
}
