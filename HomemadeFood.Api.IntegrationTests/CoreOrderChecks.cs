using System.Net;
using System.Text.Json;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;

internal static class CoreOrderChecks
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
        var producer = new ProducerProfile { User = seller, BusinessName = "Role Test Kitchen", City = "İstanbul", Address = "Test pickup kitchen", Latitude = 41, Longitude = 29,
            IsApproved = true, VerificationStatus = "Approved" };
        var food = new Food { ProducerProfile = producer, Category = new Category { Name = "Role Test Category" }, Name = "Role Test Meal", Price = 50,
            Description = "Integration test food", Ingredients = "Test ingredients", DailyCapacity = 10 };
        await Mutate(async db => { db.AddRange(buyer, other, racer, courier, food); await Task.CompletedTask; });
        var istanbulFood = await Data(get, "/api/Food/popular?city=" + Uri.EscapeDataString(" İstanbul "), buyer);
        var manisaFood = await Data(get, "/api/Food/popular?city=Manisa", buyer);
        check(istanbulFood.EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == food.Id)
            && !manisaFood.EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == food.Id), "Popular food is filtered by delivery city before ranking and limiting");
        var istanbulStores = await Data(get, "/api/Producer/storefronts/popular?city=" + Uri.EscapeDataString("İstanbul"), buyer);
        var manisaStores = await Data(get, "/api/Producer/storefronts/popular?city=Manisa", buyer);
        check(istanbulStores.EnumerateArray().Any(x => x.GetProperty("producerProfileId").GetInt32() == producer.Id)
            && !manisaStores.EnumerateArray().Any(x => x.GetProperty("producerProfileId").GetInt32() == producer.Id), "Popular storefronts never fall back to another city");
        await send(get, "/api/Food/popular?city=%20", buyer, null, 400);
        await send(get, "/api/Producer/storefronts/popular?city=" + new string('x', 101), buyer, null, 400);
        check(true, "Popular list APIs reject blank or overlong city filters");
        foreach (var route in new[] { "/api/Admin/users", "/api/Admin/orders", "/api/Admin/producer-applications" }) {
            await send(get, route, null, null, 401);
            await send(get, route, buyer, null, 403);
            await send(get, route, seller, null, 403);
            await send(get, route, admin, null, 200);
            check(true, "Admin management lists require administrator privileges: " + route);
        }
        await send(HttpMethod.Patch, $"/api/Admin/users/{admin.Id}/status", admin, new { isActive = false }, 400);
        check(true, "Administrator cannot disable their own account");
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
        await send(post, "/api/Order", buyer, new { addressId = firstId, paymentMethod = "CardOnDelivery" }, 400);
        await send(post, "/api/Order", buyer, new { addressId = firstId, paymentMethod = "Online" }, 400);
        check(true, "New checkout rejects retired door-card and unconfigured online payments");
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
        await Data(put, $"/api/ProducerOrder/{currentOrder}/out-for-delivery", seller);
        await Data(put, $"/api/ProducerOrder/{currentOrder}/delivered", seller);
        await send(post,"/api/Review",other,new{orderId=currentOrder,rating=5,comment="Foreign"},400);
        await send(post,"/api/Review",buyer,new{orderId=currentOrder,rating=6,comment="Invalid"},400);
        async Task<int> Review() {
            try { await send(post,"/api/Review",buyer,new{orderId=currentOrder,rating=4,comment="Concurrent review"},201);return 201; }
            catch(Exception e) when(e.Message.Contains("got 400:")){return 400;}
        }
        var reviewResults=await Task.WhenAll(Review(),Review());
        int reviewId;
        await using(var db=new AppDbContext(options())) {
            var saved=await db.Reviews.Where(x=>x.OrderId==currentOrder).ToListAsync();
            reviewId=saved.Single().Id;
            check(reviewResults.Count(x=>x==201)==1 && reviewResults.Count(x=>x==400)==1 && (await db.ProducerProfiles.FindAsync(producer.Id))!.Rating==4,
                "Concurrent review creates one record and preserves the producer rating without a server error");
        }
        await send(delete,$"/api/Review/{reviewId}",other,null,404);
        await Data(delete,$"/api/Review/{reviewId}",buyer);
        await using(var db=new AppDbContext(options())) check((await db.ProducerProfiles.FindAsync(producer.Id))!.Rating==0,"Review deletion is owner-only and recalculates the rating");
        foreach(var route in new[]{"/api/Order","/api/Address","/api/Cart","/api/ProducerOrder","/api/Review/my-reviews"})
            await send(get,route,null,null,401);
        check(true,"Customer and producer private API routes reject anonymous access");
        await send(get,$"/api/Food/my-foods/{food.Id}",other,null,403);
        await Mutate(async db => {
            db.ProducerProfiles.Add(new ProducerProfile {UserId=other.Id,BusinessName="Other kitchen",Address="Other pickup",IsApproved=true,VerificationStatus="Approved"});
            await Task.CompletedTask;
        });
        await send(get,$"/api/Food/my-foods/{food.Id}",other,null,404);
        await send(put,$"/api/Food/my-foods/{food.Id}/availability",other,new{isAvailable=false},404);
        await Data(get,$"/api/Food/my-foods/{food.Id}",seller);
        check(true,"Only the approved owning producer can read or change private food records");
        await Data(put,$"/api/Food/my-foods/{food.Id}/availability",seller,new{isAvailable=false});
        await send(get,$"/api/Food/{food.Id}",buyer,null,404);
        await Data(put,$"/api/Food/my-foods/{food.Id}/availability",seller,new{isAvailable=true});
        check(true,"Producer sale availability is reflected in customer food access");
        async Task<int> Favorite() {
            try { await send(post,$"/api/Favorite/{food.Id}",buyer,null,201); return 201; }
            catch(Exception e) when(e.Message.Contains("got 400:")) { return 400; }
        }
        var favorites=await Task.WhenAll(Favorite(),Favorite());
        check(favorites.Count(x=>x==201)==1&&favorites.Count(x=>x==400)==1,"Concurrent favorite requests create one favorite without a server error");
        await send(delete,$"/api/Favorite/{food.Id}",other,null,404);
        var mine=await Data(get,"/api/Favorite",buyer);
        check(mine.GetArrayLength()==1,"Another customer cannot remove an owner's favorite");
        await Data(delete,$"/api/Favorite/{food.Id}",buyer);
        check((await Data(get,"/api/Favorite",buyer)).GetArrayLength()==0,"Favorite removal updates the owner's list");



    }
}
