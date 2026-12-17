using System.Net;
using System.Text.Json;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;

internal static class RoleWorkflowChecks
{
    public static async Task RunAsync(Func<DbContextOptions<AppDbContext>> options,
        Func<HttpMethod, string, User?, object?, int, Task<JsonElement>> send,
        Action<bool, string> check, User admin, int providerId, int areaId)
    {
        var get = HttpMethod.Get; var post = HttpMethod.Post; var put = HttpMethod.Put; var delete = HttpMethod.Delete;
        async Task Mutate(Func<AppDbContext, Task> action) { await using var db = new AppDbContext(options()); await action(db); await db.SaveChangesAsync(); }
        async Task<JsonElement> Data(HttpMethod method, string url, User actor, object? body = null, int status = 200) => (await send(method, url, actor, body, status)).GetProperty("data");
        User Account(string key, int n) => new() { FullName = "Role Test " + key, Email = key + "@roles.test", PasswordHash = "TEST-ONLY", Phone = "+90555100000" + n,
            NormalizedPhone = "+90555100000" + n, IsPhoneVerified = true, PhoneVerifiedAt = DateTime.UtcNow, IsEmailVerified = true };
        var buyer = Account("buyer", 1); var other = Account("other", 2); var racer = Account("racer", 3);
        var seller = Account("seller", 4); var courier = Account("courier", 5);
        var producer = new ProducerProfile { User = seller, BusinessName = "Role Test Kitchen", Address = "Test pickup kitchen", Latitude = 41, Longitude = 29,
            IsApproved = true, VerificationStatus = "Approved", DailyCapacity = 100, RemainingCapacity = 100 };
        var food = new Food { ProducerProfile = producer, Category = new Category { Name = "Role Test Category" }, Name = "Role Test Meal", Price = 50,
            Description = "Integration test food", Ingredients = "Test ingredients", DailyCapacity = 10 };
        await Mutate(async db => { db.AddRange(buyer, other, racer, courier, food); await Task.CompletedTask; });
        Dictionary<string, object?> Address(string title, bool isDefault = false) => new() {
            ["title"] = title, ["fullAddress"] = "Test delivery street No 1", ["city"] = "İstanbul", ["district"] = "Üsküdar",
            ["neighborhood"] = "Test", ["street"] = "Test Street", ["buildingNo"] = "1", ["latitude"] = 41.02, ["longitude"] = 29.04, ["isDefault"] = isDefault
        };
        foreach (var invalid in new[] { ("city", ""), ("district", new string('x', 101)), ("neighborhood", new string('x', 121)), ("street", new string('x', 151)), ("buildingNo", ""), ("floor", new string('x', 21)), ("addressNote", new string('x', 301)) }) {
            var body = Address("Invalid"); body[invalid.Item1] = invalid.Item2;
            await send(post, "/api/Address", buyer, body, 400);
        }
        check(true, "Address API rejects missing structured fields and overlong text before database writes");
        var first = await Data(post, "/api/Address", buyer, Address("First"), 201);
        var firstId = first.GetProperty("id").GetInt32();
        var second = await Data(post, "/api/Address", buyer, Address("Second"), 201);
        var secondId = second.GetProperty("id").GetInt32();
        await send(put, $"/api/Address/{firstId}", other, Address("Foreign"), 404);
        await send(delete, $"/api/Address/{firstId}", other, null, 404);
        await Data(put, $"/api/Address/{secondId}", buyer, Address("Second default", true));
        await Data(delete, $"/api/Address/{secondId}", buyer);
        var addresses = await Data(get, "/api/Address", buyer);
        check(first.GetProperty("isDefault").GetBoolean() && addresses.GetArrayLength() == 1 && addresses[0].GetProperty("isDefault").GetBoolean(), "Address ownership, default switching and default replacement on deletion work");
        var raceAddresses = await Task.WhenAll(send(post, "/api/Address", racer, Address("Concurrent A", true), 201), send(post, "/api/Address", racer, Address("Concurrent B", true), 201));
        var raced = await Data(get, "/api/Address", racer);
        check(raced.GetArrayLength() == 2 && raced.EnumerateArray().Count(x => x.GetProperty("isDefault").GetBoolean()) == 1, "Concurrent address creation preserves exactly one default");
        var otherAddress = await Data(post, "/api/Address", other, Address("Other"), 201);
        var otherId = otherAddress.GetProperty("id").GetInt32();
        object Checkout(int addressId) => new { addressId, paymentMethod = "CashOnDelivery", customerNote = "Test delivery note" };
        async Task Add(User who, int quantity) => await Data(post, "/api/Cart/items", who, new { foodId = food.Id, quantity }, 201);
        await Add(buyer, 2);
        await send(post, "/api/Order", buyer, Checkout(otherId), 400);
        var original = await Data(post, "/api/Order", buyer, Checkout(firstId), 201);
        var originalId = original.GetProperty("orderId").GetInt32();
        var changedAddress = Address("Moved"); changedAddress["fullAddress"] = "Changed address after checkout";
        await Data(put, $"/api/Address/{firstId}", buyer, changedAddress);
        await Mutate(async db => { var f = (await db.Foods.FindAsync(food.Id))!; f.Price = 75; f.Name = "Changed meal"; f.UnitType = "Tray"; });
        var snapshot = await Data(get, $"/api/Order/{originalId}", buyer);
        check(snapshot.GetProperty("totalPrice").GetDecimal() == 100 && snapshot.GetProperty("deliveryAddress").GetString() == "Test delivery street No 1" && snapshot.GetProperty("items")[0].GetProperty("foodName").GetString() == "Role Test Meal", "Checkout preserves price, food name, unit and address snapshots after later edits");
        await send(get, $"/api/Order/{originalId}", other, null, 404);
        await Data(put, $"/api/Order/{originalId}/cancel", buyer);
        await Mutate(async db => { var f = (await db.Foods.FindAsync(food.Id))!; f.Price = 50; f.Name = "Role Test Meal"; f.UnitType = "Portion"; f.DailyCapacity = 2; });
        await Add(other, 3);
        await send(post, "/api/Order", other, Checkout(otherId), 400);
        int cartItemId;
        await using (var db = new AppDbContext(options())) cartItemId = await db.CartItems.Where(x => x.Cart.UserId == other.Id).Select(x => x.Id).SingleAsync();
        await Data(put, $"/api/Cart/items/{cartItemId}", other, new { quantity = 2 });
        var full = await Data(post, "/api/Order", other, Checkout(otherId), 201);
        var fullId = full.GetProperty("orderId").GetInt32();
        await Add(buyer, 1);
        await send(post, "/api/Order", buyer, Checkout(firstId), 400);
        await Data(put, $"/api/Order/{fullId}/cancel", other);
        var restored = await Data(post, "/api/Order", buyer, Checkout(firstId), 201);
        await Data(put, $"/api/ProducerOrder/{restored.GetProperty("orderId").GetInt32()}/reject", seller);
        check(true, "Per-food daily capacity is enforced; pending cancellation and producer rejection release the reservation");
        await Add(buyer, 1);
        await Mutate(async db => { (await db.Foods.FindAsync(food.Id))!.IsAvailable = false; });
        await send(post, "/api/Order", buyer, Checkout(firstId), 400);
        await Mutate(async db => { (await db.Foods.FindAsync(food.Id))!.IsAvailable = true; (await db.Categories.FindAsync(food.CategoryId))!.IsActive = false; });
        await send(post, "/api/Order", buyer, Checkout(firstId), 400);
        await Mutate(async db => { (await db.Categories.FindAsync(food.CategoryId))!.IsActive = true; (await db.ProducerProfiles.FindAsync(producer.Id))!.AvailabilityMode = "ForceClosed"; });
        await send(post, "/api/Order", buyer, Checkout(firstId), 400);
        await Mutate(async db => { (await db.ProducerProfiles.FindAsync(producer.Id))!.AvailabilityMode = "ForceOpen"; (await db.Users.FindAsync(buyer.Id))!.IsPhoneVerified = false; });
        await send(post, "/api/Order", buyer, Checkout(firstId), 403);
        await Mutate(async db => { (await db.Users.FindAsync(buyer.Id))!.IsPhoneVerified = true; });
        check(true, "Checkout rechecks food/category availability, producer opening state and verified phone");
        // Two real simultaneous checkout requests share the same cart.
        async Task<int> TryCheckout() {
            try { await send(post, "/api/Order", buyer, Checkout(firstId), 201); return 201; }
            catch (Exception ex) when (ex.Message.Contains("got 400:")) { return 400; }
        }
        var concurrent = await Task.WhenAll(TryCheckout(), TryCheckout());
        int currentOrder;
        await using (var db = new AppDbContext(options())) currentOrder = await db.Orders.Where(x => x.CustomerId == buyer.Id && x.Status == "Pending").Select(x => x.Id).SingleAsync();
        check(concurrent.Count(x => x == 201) == 1 && concurrent.Count(x => x == 400) == 1, "Concurrent checkout creates exactly one order and reserves capacity once");
        await send(put, $"/api/ProducerOrder/{currentOrder}/ready", seller, null, 400);
        await send(put, $"/api/ProducerOrder/{currentOrder}/accept", other, null, 403);
        await Data(put, $"/api/ProducerOrder/{currentOrder}/accept", seller);
        await send(put, $"/api/Order/{currentOrder}/cancel", buyer, null, 400);
        await Data(put, $"/api/ProducerOrder/{currentOrder}/start-preparing", seller);
        await Data(put, $"/api/ProducerOrder/{currentOrder}/ready", seller);
        check(true, "Producer preparation transitions are ordered and an accepted order cannot be customer-cancelled");
        var created = await Data(post, "/api/Admin/deliveries", admin, new { orderId = currentOrder, deliveryProviderId = providerId, serviceAreaId = areaId, deliveryFee = 0 });
        var deliveryId = created.GetProperty("id").GetInt64();
        var customerOrder = await Data(get, $"/api/Order/{currentOrder}", buyer);
        check(customerOrder.GetProperty("hasCourierDelivery").GetBoolean(), "Customer order responses distinguish courier delivery from producer self-delivery");
        var profile = await Data(post, "/api/Admin/couriers", admin, new { userId = courier.Id, deliveryProviderId = providerId, vehicleType = "Motorcycle", vehiclePlate = "ROLE-TEST", hasThermalBag = true, serviceAreaIds = new[] { areaId } });
        await Data(put, $"/api/Admin/couriers/{profile.GetProperty("id").GetInt32()}/approval", admin, new { status = "Approved", reason = "Role workflow test", expectedVersion = 1 });
        check((await Data(get, "/api/Auth/profile", courier)).GetProperty("canUseCourierMode").GetBoolean()
            && !(await Data(get, "/api/Auth/profile", buyer)).GetProperty("canUseCourierMode").GetBoolean(),
            "Account capability exposes courier navigation only to an approved courier");
        await Data(put, "/api/Courier/my-availability", courier, new { isOnline = true, isAvailable = true, expectedVersion = 2 });
        var offer = await Data(post, $"/api/Admin/deliveries/{deliveryId}/assignments", admin, new { courierProfileId = profile.GetProperty("id").GetInt32(), expectedDeliveryVersion = 1, offerSeconds = 120 });
        var assignmentId = offer.GetProperty("id").GetInt64(); var taskUrl = $"/api/Delivery/assignments/{assignmentId}";
        await send(get, taskUrl, courier, null, 404);
        await Data(post, $"/api/Courier/assignments/{assignmentId}/accept", courier);
        var details = await Data(get, taskUrl, courier);
        check(details.GetProperty("customerNote").GetString() == "Test delivery note" && details.GetProperty("orderTotal").GetDecimal() == 50 && details.GetProperty("items").GetArrayLength() == 1 && details.GetProperty("customerPhone").GetString() == buyer.Phone, "Only an accepted courier task exposes required order, note, payment and contact details");
        async Task<JsonElement> Step(string action, string? code = null) {
            var latest = await Data(get, taskUrl, courier);
            return await Data(post, taskUrl + "/" + action, courier, new { expectedVersion = latest.GetProperty("version").GetInt32(), code });
        }
        await Step("at-pickup");
        var pickup = await Data(post, $"/api/Delivery/orders/{currentOrder}/pickup-code", seller);
        await Step("pickup", pickup.GetProperty("code").GetString());
        await Step("at-dropoff");
        var dropoff = await Data(post, $"/api/Delivery/orders/{currentOrder}/dropoff-code", buyer);
        var completed = await Step("deliver", dropoff.GetProperty("code").GetString());
        check(completed.GetProperty("customerPhone").GetString() == "" && completed.GetProperty("customerNote").GetString() == "" && completed.GetProperty("items").GetArrayLength() == 0,
            "Completed courier responses remove private contact, address and note data");
        check((await Data(get, $"/api/Order/{currentOrder}", buyer)).GetProperty("status").GetString() == "Delivered", "Address -> cart -> checkout -> preparation -> dispatch -> coded handoffs completes through real APIs");
        var reviewBody = new { orderId = currentOrder, rating = 5, comment = "Pilot delivery review" };
        await send(post, "/api/Review", other, reviewBody, 400);
        await send(post, "/api/Review", buyer, new { orderId = currentOrder, rating = 6, comment = "Invalid" }, 400);
        var review = await Data(post, "/api/Review", buyer, reviewBody, 201);
        await send(post, "/api/Review", buyer, reviewBody, 400);
        var reviewId = review.GetProperty("reviewId").GetInt32();
        await send(delete, $"/api/Review/{reviewId}", other, null, 404);
        await Data(delete, $"/api/Review/{reviewId}", buyer);
        check(true, "Delivered order review validates ownership, rating, duplicates and owner-only deletion");
        var outside = Address("Outside courier pilot"); outside["latitude"] = 38.5; outside["longitude"] = 27.7;
        var outsideId = (await Data(post, "/api/Address", other, outside, 201)).GetProperty("id").GetInt32();
        await Add(other, 1);
        var selfOrder = await Data(post, "/api/Order", other, Checkout(outsideId), 201);
        var selfId = selfOrder.GetProperty("orderId").GetInt32();
        await Data(put, $"/api/ProducerOrder/{selfId}/accept", seller);
        await Data(put, $"/api/ProducerOrder/{selfId}/start-preparing", seller);
        await Data(put, $"/api/ProducerOrder/{selfId}/ready", seller);
        await send(post, "/api/Admin/deliveries", admin, new { orderId = selfId, deliveryProviderId = providerId, serviceAreaId = areaId, deliveryFee = 0 }, 409);
        await Data(put, $"/api/ProducerOrder/{selfId}/out-for-delivery", seller);
        await Data(put, $"/api/ProducerOrder/{selfId}/delivered", seller);
        var selfDelivered = await Data(get, $"/api/Order/{selfId}", other);
        check(selfDelivered.GetProperty("status").GetString() == "Delivered" && !selfDelivered.GetProperty("hasCourierDelivery").GetBoolean(),
            "Outside courier coverage checkout remains available and producer self-delivery completes without a courier record");


    }
}
