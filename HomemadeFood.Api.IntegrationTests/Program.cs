using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

if (args.Contains("--offline")) { OfflineCapacityChecks.Run(); return; }
if (args.Contains("--device-fixture")) { await DeviceFixture.RunAsync(args); return; }

// Run against a generated, disposable database. Never writes application data or
// prints credentials/tokens. Requires TEST_MYSQL_CONNECTION and --api-dll <path>.
var rootConnection = Environment.GetEnvironmentVariable("TEST_MYSQL_CONNECTION")
    ?? throw new InvalidOperationException("TEST_MYSQL_CONNECTION is required.");
var apiIndex = Array.IndexOf(args, "--api-dll");
if (apiIndex < 0 || apiIndex + 1 >= args.Length) throw new ArgumentException("--api-dll is required.");
var apiDll = Path.GetFullPath(args[apiIndex + 1]);
var database = "hf_courier_test_" + Guid.NewGuid().ToString("N");
var connection = new MySqlConnectionStringBuilder(rootConnection) { Database = database };
var serverConnection = new MySqlConnectionStringBuilder(rootConnection) { Database = "" };
Process? api = null;
var log = new System.Text.StringBuilder();
var passed = 0;
var signingKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));
var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Jwt:Key"] = signingKey, ["Jwt:Issuer"] = "CourierTests", ["Jwt:Audience"] = "CourierTests", ["Jwt:ExpireMinutes"] = "60"
}).Build();
var tokens = new JwtTokenGenerator(config);
DbContextOptions<AppDbContext> Options() => new DbContextOptionsBuilder<AppDbContext>().UseMySql(connection.ConnectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
async Task Mutate(Func<AppDbContext, Task> action)
{
    await using var db = new AppDbContext(Options()); await action(db); await db.SaveChangesAsync();
}
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name); passed++;
}
try
{
    await using (var server = new MySqlConnection(serverConnection.ConnectionString))
    { await server.OpenAsync(); await new MySqlCommand($"CREATE DATABASE `{database}` CHARACTER SET utf8mb4;", server).ExecuteNonQueryAsync(); }
    await using (var db = new AppDbContext(Options()))
    {
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261210124218_AddCourierDeliveryInfrastructure");
        // Exercise upgrade of pre-existing configuration, not only fresh tables.
        await db.Database.ExecuteSqlRawAsync("INSERT INTO DeliveryProviders (Id, Name, IsActive, CreatedAt) VALUES (1000000, 'Legacy provider', 0, UTC_TIMESTAMP()); INSERT INTO ServiceAreas (Id, Code, Name, City, BoundaryGeoJson, IsActive, CreatedAt) VALUES (1000000, 'LEGACY', 'Legacy area', 'Istanbul', '{{}}', 0, UTC_TIMESTAMP()); INSERT INTO DeliveryProviderServiceAreas (DeliveryProviderId, ServiceAreaId, IsActive) VALUES (1000000, 1000000, 0);");
        await migrator.MigrateAsync();
        Check((await db.DeliveryProviders.FindAsync(1000000))!.Version == 1 && (await db.ServiceAreas.FindAsync(1000000))!.Version == 1 && (await db.DeliveryProviderServiceAreas.FindAsync(1000000, 1000000))!.Version == 1, "Upgrade preserves existing configuration and initializes all versions to 1");
    }
    var admin = new User { FullName = "Test Admin", Email = "admin@courier.test", Phone = "+905550000001", PasswordHash = "TEST-ONLY", Role = "Admin" };
    var user1 = new User { FullName = "Courier One", Email = "one@courier.test", Phone = "+905550000002", PasswordHash = "TEST-ONLY" };
    var user2 = new User { FullName = "Courier Two", Email = "two@courier.test", Phone = "+905550000003", PasswordHash = "TEST-ONLY" };
    var customer = new User { FullName = "Test Customer", Email = "customer@courier.test", Phone = "+905550000004", PasswordHash = "TEST-ONLY" };
    var provider = new DeliveryProvider { Name = "TEST ONLY", IsActive = true };
    var area1 = new ServiceArea { Code = "TEST-1", Name = "Test 1", City = "Istanbul", BoundaryGeoJson = "{}", IsActive = true };
    var area2 = new ServiceArea { Code = "TEST-2", Name = "Test 2", City = "Istanbul", BoundaryGeoJson = "{}", IsActive = true };
    var producerAccount = new User { FullName = "Test Producer", Email = "producer@courier.test", Phone = "+905550000008", PasswordHash = "TEST-ONLY" };
    var producer = new ProducerProfile { User = producerAccount, BusinessName = "Test Kitchen", Address = "Test", IsApproved = true };
    await Mutate(async db => { db.AddRange(admin, user1, user2, customer, provider, area1, area2, producer); await Task.CompletedTask; });
    await Mutate(async db => { db.DeliveryProviderServiceAreas.AddRange(new DeliveryProviderServiceArea { DeliveryProviderId = provider.Id, ServiceAreaId = area1.Id, IsActive = true }, new DeliveryProviderServiceArea { DeliveryProviderId = provider.Id, ServiceAreaId = area2.Id, IsActive = true }); await Task.CompletedTask; });
    var orders = Enumerable.Range(0, 8).Select(_ => new Order { CustomerId = customer.Id, ProducerProfileId = producer.Id, Status = "Preparing", DeliveryAddress = "Test", DeliveryLatitude = 41, DeliveryLongitude = 29 }).ToArray();
    await Mutate(async db => { db.Orders.AddRange(orders); await Task.CompletedTask; });
    var deliveries = orders.Select((o, i) => new Delivery { OrderId = o.Id, DeliveryProviderId = provider.Id, ServiceAreaId = i == 2 ? area2.Id : area1.Id, PickupAddress = "Test", DropoffAddress = "Test" }).ToArray();
    await Mutate(async db => { db.Deliveries.AddRange(deliveries); await Task.CompletedTask; });
    var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Path.GetDirectoryName(apiDll)!, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
    start.ArgumentList.Add(apiDll); start.ArgumentList.Add("--urls"); start.ArgumentList.Add($"http://127.0.0.1:{port}");
    start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
    start.Environment["Delivery__DemoEnabled"] = args.Contains("--demo-disabled") ? "false" : "true";
    start.Environment["ConnectionStrings__DefaultConnection"] = connection.ConnectionString;
    start.Environment["Jwt__Key"] = signingKey; start.Environment["Jwt__Issuer"] = "CourierTests"; start.Environment["Jwt__Audience"] = "CourierTests";
    start.Environment["Verification__HashKey"] = Convert.ToBase64String(new byte[32]);
    start.Environment["GoogleMaps__GeocodingApiKey"] = "test-key-not-used";
    api = Process.Start(start) ?? throw new Exception("Test API did not start.");
    api.OutputDataReceived += (_, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
    api.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
    api.BeginOutputReadLine(); api.BeginErrorReadLine();
    using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(20) };
    for (var attempt = 0; ; attempt++)
    {
        try { using var ready = await http.GetAsync("/api/Courier/my-availability"); break; }
        catch (HttpRequestException) when (attempt < 80 && !api.HasExited) { await Task.Delay(150); }
    }
    async Task<JsonElement> Send(HttpMethod method, string url, User? user, object? body, int expected)
    {
        using var request = new HttpRequestMessage(method, url);
        if (user != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GenerateToken(user));
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if ((int)response.StatusCode != expected) throw new Exception($"{method} {url}: expected {expected}, got {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }
    async Task<JsonElement> Data(HttpMethod method, string url, User user, object? body = null) => (await Send(method, url, user, body, 200)).GetProperty("data");
    var post = HttpMethod.Post; var put = HttpMethod.Put; var get = HttpMethod.Get;
    if (args.Contains("--demo-disabled")) {
        var capabilities = await Data(get, "/api/ExternalDelivery/admin", admin);
        Check(!capabilities.GetProperty("demoEnabled").GetBoolean() && !capabilities.GetProperty("liveProviderAvailable").GetBoolean(), "Demo disabled and live provider unavailable are reported accurately");
        await Send(post, "/api/ExternalDelivery/demo/requests", admin, new {orderId=orders[0].Id},404);
        await Send(post, "/api/ExternalDelivery/demo/1/events", admin, new {expectedVersion=1,status="Assigned"},404);
        await Send(post,"/api/ExternalDelivery/demo/1/retry",admin,new {expectedVersion=1},404);
        Check(true,"Demo write endpoints fail closed when disabled");
        await Send(post,"/api/ExternalDelivery/requests",admin,new{orderId=orders[0].Id},503);
        Check(true,"Live dispatch cannot fall back to demo");
        Console.WriteLine($"ALL {passed} DEMO GUARD CHECKS PASSED"); return;
    }
    var registrationEmail = "registration@courier.test";
    var registrationPassword = "Aa!" + Guid.NewGuid().ToString("N") + "7";
    await Send(post, "/api/Auth/register", null, new { fullName = "Registered Test Courier", email = registrationEmail, password = registrationPassword }, 201);
    await Send(post, "/api/Auth/login", null, new { email = registrationEmail, password = registrationPassword }, 403);
    string? emailCode = null;
    for (var i = 0; i < 40 && emailCode == null; i++)
    {
        lock (log) { var matches = System.Text.RegularExpressions.Regex.Matches(log.ToString(), @"Code:\s*(\d{6})"); if (matches.Count > 0) emailCode = matches[^1].Groups[1].Value; }
        if (emailCode == null) await Task.Delay(100);
    }
    if (emailCode == null) throw new Exception("Development verification code was not produced for the isolated test account.");
    await Send(post, "/api/Auth/verify-email", null, new { email = registrationEmail, code = emailCode }, 200);
    var registeredLogin = await Send(post, "/api/Auth/login", null, new { email = registrationEmail, password = registrationPassword }, 200);
    Check(registeredLogin.GetProperty("data").GetProperty("token").GetString()?.Length > 20, "Registration -> email verification -> real password login works in the isolated test database");
    if (!args.Contains("--legacy-fleet")) {
        using (var invalid = new HttpRequestMessage(get,"/api/Order")) {
            invalid.Headers.Authorization = new AuthenticationHeaderValue("Bearer","not-a-jwt");
            using var rejected = await http.SendAsync(invalid);
            Check(rejected.StatusCode == HttpStatusCode.Unauthorized,"Invalid JWT cannot access customer orders");
        }
        customer.Role="Admin";
        await Send(get,"/api/ExternalDelivery/admin",customer,null,401);
        customer.Role="Customer";
        Check(true,"A token role that differs from the database cannot elevate privileges");
        await Mutate(async db => { (await db.Users.FindAsync(customer.Id))!.IsActive=false; });
        await Send(get,"/api/Order",customer,null,401);
        await Mutate(async db => { (await db.Users.FindAsync(customer.Id))!.IsActive=true; });
        Check(true,"Disabled users cannot reuse an existing token");
        await SupportChecks.RunAsync(Options, Send, Check, admin);
        await CoreOrderChecks.RunAsync(Options, Send, Check, admin, provider.Id, area1.Id);
        await ExternalDeliveryChecks.RunAsync(Options, Send, Check, admin, customer, user1, producerAccount, producer.Id);
        foreach (var route in new[] { "/api/Courier/my-availability", "/api/Admin/couriers", "/api/Admin/deliveries" }) {
            using var retired = await http.GetAsync(route);
            Check(retired.StatusCode == HttpStatusCode.NotFound, "Retired internal fleet endpoint is absent: " + route);
        }
        Console.WriteLine($"ALL {passed} EXTERNAL DELIVERY CHECKS PASSED"); return;
    }

    await Send(get, "/api/Admin/couriers", null, null, 401);
    await Send(get, "/api/Admin/couriers", customer, null, 403);
    await Send(get, "/api/Courier/my-availability", customer, null, 403);
    Check(true, "Unauthenticated, non-admin and non-courier access is blocked");
    await Send(post, "/api/Admin/couriers", admin, new { userId = user1.Id, deliveryProviderId = provider.Id, vehicleType = "Invalid", vehiclePlate = "TEST", serviceAreaIds = new[] { area1.Id } }, 400);
    Check(true, "Invalid profile input is rejected");
    async Task<int> Create(User user) => (await Data(post, "/api/Admin/couriers", admin, new { userId = user.Id, deliveryProviderId = provider.Id, vehicleType = "Motorcycle", vehiclePlate = "TEST", hasThermalBag = true, serviceAreaIds = new[] { area1.Id } })).GetProperty("id").GetInt32();
    var courier1 = await Create(user1); var courier2 = await Create(user2);
    await Send(post, "/api/Admin/couriers", admin, new { userId = user1.Id, deliveryProviderId = provider.Id, vehicleType = "Motorcycle", vehiclePlate = "TEST", serviceAreaIds = new[] { area1.Id } }, 409);
    await Send(put, "/api/Courier/my-availability", user1, new { isOnline = true, isAvailable = true, expectedVersion = 1 }, 403);
    Check(true, "Profiles start pending; duplicates and availability before approval are blocked");
    async Task Approve(int id) => await Data(put, $"/api/Admin/couriers/{id}/approval", admin, new { status = "Approved", reason = "Test approval", expectedVersion = 1 });
    await Approve(courier1); await Approve(courier2);
    await Send(put, $"/api/Admin/couriers/{courier1}/approval", admin, new { status = "Suspended", reason = "Test", expectedVersion = 1 }, 409);
    Check(true, "Approval succeeds; stale review versions are rejected");
    async Task Online(User user)
    {
        var state = await Data(get, "/api/Courier/my-availability", user);
        await Data(put, "/api/Courier/my-availability", user, new { isOnline = true, isAvailable = true, expectedVersion = state.GetProperty("version").GetInt32() });
    }
    await Send(put, "/api/Courier/my-availability", user1, new { isOnline = false, isAvailable = true, expectedVersion = 2 }, 400);
    await Online(user1); await Online(user2);
    await Send(put, "/api/Courier/my-availability", user1, new { isOnline = true, isAvailable = true, expectedVersion = 2 }, 409);
    Check(true, "Availability validation and optimistic concurrency work");
    object Offer(int courier, int version = 1) => new { courierProfileId = courier, expectedDeliveryVersion = version, offerSeconds = 120 };
    await Send(post, $"/api/Admin/deliveries/{deliveries[2].Id}/assignments", admin, Offer(courier1), 409);
    await Mutate(async db => { (await db.CourierAvailabilities.FindAsync(courier1))!.LastSeenAt = DateTime.UtcNow.AddMinutes(-10); });
    await Send(post, $"/api/Admin/deliveries/{deliveries[0].Id}/assignments", admin, Offer(courier1), 409);
    await Online(user1);
    Check(true, "Wrong-area and stale-heartbeat assignments are rejected");
    var offer = await Data(post, $"/api/Admin/deliveries/{deliveries[0].Id}/assignments", admin, Offer(courier1));
    var assignmentId = offer.GetProperty("id").GetInt64();
    await Send(post, $"/api/Admin/deliveries/{deliveries[1].Id}/assignments", admin, Offer(courier1), 409);
    await Send(post, $"/api/Admin/deliveries/{deliveries[0].Id}/assignments", admin, Offer(courier2, 2), 409);
    await Send(post, $"/api/Courier/assignments/{assignmentId}/accept", user2, null, 404);
    Check(true, "Busy courier, duplicate delivery and another courier's task are blocked");
    var mine = await Data(get, "/api/Courier/my-assignments", user1);
    Check(mine.GetArrayLength() == 1 && !mine[0].TryGetProperty("pickupAddress", out _), "Task list is scoped and does not expose pickup/dropoff addresses");
    await Data(post, $"/api/Courier/assignments/{assignmentId}/accept", user1);
    await Data(post, $"/api/Courier/assignments/{assignmentId}/accept", user1);
    await Send(put, $"/api/Admin/couriers/{courier1}/approval", admin, new { status = "Suspended", reason = "Test", expectedVersion = 2 }, 409);
    await using (var db = new AppDbContext(Options()))
        Check(await db.DeliveryEvents.CountAsync(x => x.EventType == "CourierAccepted") == 1 && (await db.Orders.FindAsync(orders[0].Id))!.Status == "Preparing", "Accept retry is idempotent and does not change food preparation status");
    var availability = await Data(get, "/api/Courier/my-availability", user1);
    Check(availability.GetProperty("hasActiveAssignment").GetBoolean() && !availability.GetProperty("isAvailable").GetBoolean(), "An active assignment is reflected in effective availability");
    await Send(put, "/api/Courier/my-availability", user1, new { isOnline = false, isAvailable = false, expectedVersion = availability.GetProperty("version").GetInt32() }, 409);
    Check(true, "Active couriers cannot silently go offline or be suspended");
    var declineOffer = await Data(post, $"/api/Admin/deliveries/{deliveries[1].Id}/assignments", admin, Offer(courier2));
    var declineId = declineOffer.GetProperty("id").GetInt64();
    await Data(post, $"/api/Courier/assignments/{declineId}/decline", user2);
    await Data(post, $"/api/Courier/assignments/{declineId}/decline", user2);
    var next = await Data(post, $"/api/Admin/deliveries/{deliveries[1].Id}/assignments", admin, Offer(courier2, 3));
    var expiredId = next.GetProperty("id").GetInt64();
    await Mutate(async db => { (await db.DeliveryAssignments.FindAsync(expiredId))!.ExpiresAt = DateTime.UtcNow.AddMinutes(-1); });
    await Send(post, $"/api/Courier/assignments/{expiredId}/accept", user2, null, 409);
    await Data(get, "/api/Courier/my-assignments", user2);
    var dispatch = await Data(get, "/api/Admin/deliveries", admin);
    var version = dispatch.EnumerateArray().Single(x => x.GetProperty("id").GetInt64() == deliveries[1].Id).GetProperty("version").GetInt32();
    await Data(post, $"/api/Admin/deliveries/{deliveries[1].Id}/assignments", admin, Offer(courier2, version));
    Check(true, "Decline, expiry and reassignment preserve history and release reservations");
    await Mutate(async db => { (await db.Orders.FindAsync(orders[3].Id))!.Status = "Cancelled"; });
    await Send(post, $"/api/Admin/deliveries/{deliveries[3].Id}/assignments", admin, Offer(courier1), 409);
    Check(true, "Cancelled orders cannot be assigned");
    var racers = new[]
    {
        new User { FullName = "Race One", Email = "race1@courier.test", Phone = "+905550000005", PasswordHash = "TEST-ONLY" },
        new User { FullName = "Race Two", Email = "race2@courier.test", Phone = "+905550000006", PasswordHash = "TEST-ONLY" }
    };
    await Mutate(async db => { db.Users.AddRange(racers); await Task.CompletedTask; });
    var racerIds = new[] { await Create(racers[0]), await Create(racers[1]) };
    await Approve(racerIds[0]); await Approve(racerIds[1]); await Online(racers[0]); await Online(racers[1]);
    async Task<int> RaceOffer(long deliveryId, int courier)
    {
        using var request = new HttpRequestMessage(post, $"/api/Admin/deliveries/{deliveryId}/assignments");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GenerateToken(admin));
        request.Content = JsonContent.Create(Offer(courier));
        using var response = await http.SendAsync(request);
        return (int)response.StatusCode;
    }
    var deliveryRace = await Task.WhenAll(RaceOffer(deliveries[4].Id, racerIds[0]), RaceOffer(deliveries[4].Id, racerIds[1]));
    Check(deliveryRace.Count(x => x == 200) == 1 && deliveryRace.Count(x => x == 409) == 1, "Concurrent offers to the same delivery have exactly one winner: " + string.Join(",", deliveryRace));
    int freeCourier;
    await using (var db = new AppDbContext(Options()))
    {
        var winner = await db.DeliveryAssignments.Where(x => x.DeliveryId == deliveries[4].Id).Select(x => x.CourierProfileId).SingleAsync();
        freeCourier = racerIds.Single(x => x != winner);
    }
    var courierRace = await Task.WhenAll(RaceOffer(deliveries[5].Id, freeCourier), RaceOffer(deliveries[6].Id, freeCourier));
    Check(courierRace.Count(x => x == 200) == 1 && courierRace.Count(x => x == 409) == 1, "Concurrent offers to the same courier have exactly one winner");
    var suspended = await Create(customer); await Approve(suspended);
    await Data(put, $"/api/Admin/couriers/{suspended}/approval", admin, new { status = "Suspended", reason = "Test suspension", expectedVersion = 2 });
    await Send(get, "/api/Courier/my-availability", customer, null, 403);
    Check(true, "Suspension immediately revokes courier access even with an existing token");
    // Regional operations: use HTTP for every configuration and delivery creation.
    const string polygon = "{\"type\":\"Polygon\",\"coordinates\":[[[28,40],[30,40],[30,42],[28,42],[28,40]]]}";
    var boundary = ServiceAreaBoundary.Parse(polygon);
    Check(boundary.Contains(41, 29) && boundary.Contains(41, 28) && !boundary.Contains(43, 29) && !boundary.Contains(double.NaN, 29), "Polygon coverage includes edges, rejects outside and non-finite coordinates");
    await Send(post, "/api/Admin/delivery-providers", null, new { name = "Provider" }, 401);
    await Send(post, "/api/Admin/delivery-providers", user1, new { name = "Provider" }, 403);
    await Send(post, "/api/Admin/service-areas", customer, new { code = "NO", name = "No", city = "Istanbul", boundaryGeoJson = polygon }, 403);
    await Send(post, "/api/Admin/deliveries", user1, new { orderId = orders[7].Id, deliveryProviderId = provider.Id, serviceAreaId = area1.Id }, 403);
    Check(true, "Configuration and delivery creation are restricted to admins");
    await Send(post, "/api/Admin/delivery-providers", admin, new { name = "   " }, 400);
    var operationsProvider = await Data(post, "/api/Admin/delivery-providers", admin, new { name = "Pilot Provider", isActive = true });
    var providerId = operationsProvider.GetProperty("id").GetInt32();
    await Send(put, $"/api/Admin/delivery-providers/{providerId}", admin, new { name = "Pilot Provider", isActive = true, expectedVersion = 99 }, 409);
    Check(true, "Provider creation validates input and rejects stale updates");
    object Region(string geometry, string code = "PILOT-API", bool active = true, int expectedVersion = 1) => new { code, name = "Pilot Area", city = "Istanbul", boundaryGeoJson = geometry, isActive = active, expectedVersion };
    var invalidGeometries = new[]
    {
        "{}", "{\"type\":\"Point\",\"coordinates\":[29,41]}",
        "{\"type\":\"Polygon\",\"coordinates\":[[[28,40],[30,42],[28,42],[30,40],[28,40]]]}",
        "{\"type\":\"Polygon\",\"coordinates\":[[[28,40],[30,40],[30,42],[28,42]]]}",
        "{\"type\":\"Polygon\",\"coordinates\":[[[28,40],[30,40],[30,142],[28,40]]]}"
    };
    foreach (var invalid in invalidGeometries) await Send(post, "/api/Admin/service-areas", admin, Region(invalid), 400);
    Check(true, "Malformed, self-intersecting, unclosed and out-of-range polygons are rejected");
    var areaResult = await Data(post, "/api/Admin/service-areas", admin, Region(polygon));
    var regionId = areaResult.GetProperty("id").GetInt32();
    await Send(post, "/api/Admin/service-areas", admin, Region(polygon, "pilot-api"), 409);
    await Data(put, $"/api/Admin/service-areas/{regionId}", admin, Region(polygon));
    await Send(put, $"/api/Admin/service-areas/{regionId}", admin, Region(polygon), 409);
    Check(true, "Region codes are normalized and duplicate/stale updates are rejected");
    await Data(put, $"/api/Admin/delivery-providers/{providerId}/service-areas/{regionId}", admin, new { isActive = true, expectedVersion = 0 });
    await Send(put, $"/api/Admin/delivery-providers/{providerId}/service-areas/{regionId}", admin, new { isActive = true, expectedVersion = 0 }, 409);
    var inactive = await Data(post, "/api/Admin/delivery-providers", admin, new { name = "Inactive" });
    await Send(put, $"/api/Admin/delivery-providers/{inactive.GetProperty("id").GetInt32()}/service-areas/{regionId}", admin, new { isActive = true, expectedVersion = 0 }, 409);
    Check(true, "Provider coverage requires active resources and correct versions");
    await Mutate(async db => { var p = (await db.ProducerProfiles.FindAsync(producer.Id))!; p.Latitude = 41; p.Longitude = 29; p.VerificationStatus = "Approved"; });
    async Task<Order> SourceOrder(string status = "Preparing", double latitude = 41)
    {
        var o = new Order { CustomerId = customer.Id, ProducerProfileId = producer.Id, Status = status, DeliveryAddress = "Snapshot destination", DeliveryLatitude = latitude, DeliveryLongitude = 29, TotalPrice = 200 };
        await Mutate(async db => { db.Orders.Add(o); await Task.CompletedTask; }); return o;
    }
    object CreateDelivery(int order, decimal fee = 25m) => new { orderId = order, deliveryProviderId = providerId, serviceAreaId = regionId, deliveryFee = fee };
    var pendingOrder = await SourceOrder("Pending");
    await Send(post, "/api/Admin/deliveries", admin, CreateDelivery(pendingOrder.Id), 409);
    var outsideOrder = await SourceOrder(latitude: 43);
    await Send(post, "/api/Admin/deliveries", admin, CreateDelivery(outsideOrder.Id), 409);
    var sourceOrder = await SourceOrder();
    await Mutate(async db => { (await db.ProducerProfiles.FindAsync(producer.Id))!.Latitude = 43; });
    await Send(post, "/api/Admin/deliveries", admin, CreateDelivery(sourceOrder.Id), 409);
    await Mutate(async db => { (await db.ProducerProfiles.FindAsync(producer.Id))!.Latitude = 41; });
    await Send(post, "/api/Admin/deliveries", admin, CreateDelivery(sourceOrder.Id, -1), 400);
    await Send(post, "/api/Admin/deliveries", admin, CreateDelivery(sourceOrder.Id, 1.001m), 400);
    Check(true, "Invalid order states, out-of-area endpoints and invalid fee precision are rejected");
    var created = await Data(post, "/api/Admin/deliveries", admin, CreateDelivery(sourceOrder.Id));
    var createdId = created.GetProperty("id").GetInt64();
    var duplicate = await Data(post, "/api/Admin/deliveries", admin, CreateDelivery(sourceOrder.Id));
    await Send(post, "/api/Admin/deliveries", admin, CreateDelivery(sourceOrder.Id, 30), 409);
    Check(duplicate.GetProperty("id").GetInt64() == createdId, "Delivery creation retries are idempotent; changed requests conflict");
    await Mutate(async db => { var p = (await db.ProducerProfiles.FindAsync(producer.Id))!; p.Address = "Changed kitchen"; p.Latitude = 41.1; });
    await using (var db = new AppDbContext(Options()))
    {
        var saved = (await db.Deliveries.FindAsync(createdId))!;
        var savedOrder = (await db.Orders.FindAsync(sourceOrder.Id))!;
        Check(saved.PickupAddress == "Test" && saved.PickupLatitude == 41 && saved.DropoffAddress == "Snapshot destination" && savedOrder.TotalPrice == 200 && savedOrder.Status == "Preparing" && await db.DeliveryEvents.CountAsync(x => x.DeliveryId == createdId && x.EventType == "DeliveryCreated") == 1, "Address snapshots and creation audit persist without changing order price/status");
    }
    await Send(put, $"/api/Admin/delivery-providers/{providerId}", admin, new { name = "Pilot Provider", isActive = false, expectedVersion = 1 }, 409);
    await Send(put, $"/api/Admin/service-areas/{regionId}", admin, Region(polygon, active: false, expectedVersion: 2), 409);
    await Send(put, $"/api/Admin/delivery-providers/{providerId}/service-areas/{regionId}", admin, new { isActive = false, expectedVersion = 1 }, 409);
    Check(true, "Open deliveries prevent disabling their provider, region or coverage");
    var concurrentOrder = await SourceOrder();
    async Task<int> CreateRace()
    {
        using var request = new HttpRequestMessage(post, "/api/Admin/deliveries");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GenerateToken(admin));
        request.Content = JsonContent.Create(CreateDelivery(concurrentOrder.Id));
        using var response = await http.SendAsync(request); return (int)response.StatusCode;
    }
    var createRace = await Task.WhenAll(CreateRace(), CreateRace());
    await using (var db = new AppDbContext(Options()))
        Check(createRace.All(x => x is 200 or 409) && createRace.Any(x => x == 200) && await db.Deliveries.CountAsync(x => x.OrderId == concurrentOrder.Id) == 1, "Concurrent delivery creation produces exactly one row");
    // Continue from an API-created delivery into the existing assignment/accept flow.
    var pilotUser = new User { FullName = "Pilot Courier", Email = "pilot@courier.test", Phone = "+905550000007", PasswordHash = "TEST-ONLY" };
    await Mutate(async db => { db.Users.Add(pilotUser); await Task.CompletedTask; });
    var pilotProfile = await Data(post, "/api/Admin/couriers", admin, new { userId = pilotUser.Id, deliveryProviderId = providerId, vehicleType = "Motorcycle", vehiclePlate = "TEST", hasThermalBag = true, serviceAreaIds = new[] { regionId } });
    var pilotId = pilotProfile.GetProperty("id").GetInt32(); await Approve(pilotId); await Online(pilotUser);
    var pilotOffer = await Data(post, $"/api/Admin/deliveries/{createdId}/assignments", admin, Offer(pilotId));
    await Data(post, $"/api/Courier/assignments/{pilotOffer.GetProperty("id").GetInt64()}/accept", pilotUser);
    Check(true, "Provider -> region -> coverage -> courier -> order delivery -> assignment -> acceptance works through HTTP");
    var taskId = pilotOffer.GetProperty("id").GetInt64();
    var taskUrl = $"/api/Delivery/assignments/{taskId}";
    var orderUrl = $"/api/Delivery/orders/{sourceOrder.Id}";
    await Send(get, taskUrl, null, null, 401);
    await Send(get, taskUrl, user1, null, 404);
    await Send(get, orderUrl, user1, null, 404);
    await Send(post, orderUrl + "/pickup-code", pilotUser, null, 404);
    await Send(post, orderUrl + "/dropoff-code", pilotUser, null, 404);
    Check(true, "Delivery details and codes are scoped to the assigned courier, producer and customer");
    var task = await Data(get, taskUrl, pilotUser);
    object Step(JsonElement state, string? code = null) => new { expectedVersion = state.GetProperty("version").GetInt32(), code };
    await Send(post, taskUrl + "/deliver", pilotUser, Step(task, "123456"), 409);
    await Send(post, orderUrl + "/pickup-code", producerAccount, null, 409);
    task = await Data(post, taskUrl + "/at-pickup", pilotUser, Step(task));
    await Send(post, taskUrl + "/pickup", pilotUser, Step(task, "123456"), 409);
    await Mutate(async db => { (await db.Orders.FindAsync(sourceOrder.Id))!.Status = "Ready"; });
    var pickupCode = await Data(post, orderUrl + "/pickup-code", producerAccount);
    var producerOrders = await Data(get, "/api/ProducerOrder", producerAccount);
    Check(producerOrders.EnumerateArray().Single(x => x.GetProperty("orderId").GetInt32() == sourceOrder.Id).GetProperty("hasCourierDelivery").GetBoolean(), "Producer responses distinguish courier orders so the app hides legacy handoff buttons");
    await Send(put, $"/api/ProducerOrder/{sourceOrder.Id}/out-for-delivery", producerAccount, null, 400);
    Check(true, "Legacy producer handoff endpoint cannot bypass courier code verification");
    await Send(post, orderUrl + "/pickup-code", producerAccount, null, 409);
    task = await Data(get, taskUrl, pilotUser);
    await Send(post, taskUrl + "/pickup", pilotUser, new { expectedVersion = 1, code = pickupCode.GetProperty("code").GetString() }, 409);
    var wrongCode = pickupCode.GetProperty("code").GetString() == "000000" ? "000001" : "000000";
    for (var i = 0; i < 5; i++)
    {
        task = await Data(get, taskUrl, pilotUser);
        await Send(post, taskUrl + "/pickup", pilotUser, Step(task, wrongCode), 400);
    }
    task = await Data(get, taskUrl, pilotUser);
    await Send(post, taskUrl + "/pickup", pilotUser, Step(task, pickupCode.GetProperty("code").GetString()), 409);
    await Send(post, orderUrl + "/pickup-code", producerAccount, null, 409);
    await using (var db = new AppDbContext(Options()))
        Check((await db.Deliveries.FindAsync(createdId))!.PickupCodeFailedAttempts == 5, "Wrong code attempts persist, lock out after five attempts and cannot be bypassed by rotation");
    await Mutate(async db => { (await db.Deliveries.FindAsync(createdId))!.PickupCodeExpiresAt = DateTime.UtcNow.AddSeconds(-1); });
    pickupCode = await Data(post, orderUrl + "/pickup-code", producerAccount);
    task = await Data(get, taskUrl, pilotUser);
    var pickupRequest = Step(task, pickupCode.GetProperty("code").GetString());
    task = await Data(post, taskUrl + "/pickup", pilotUser, pickupRequest);
    await Data(post, taskUrl + "/pickup", pilotUser, pickupRequest);
    Check(task.GetProperty("status").GetString() == "PickedUp" && task.GetProperty("orderStatus").GetString() == "OutForDelivery", "Ready order pickup requires the producer code and changes order status atomically");
    await Send(put, $"/api/ProducerOrder/{sourceOrder.Id}/delivered", producerAccount, null, 400);
    await Send(post, orderUrl + "/dropoff-code", admin, null, 404);
    var dropoffCode = await Data(post, orderUrl + "/dropoff-code", customer);
    task = await Data(get, taskUrl, pilotUser);
    task = await Data(post, taskUrl + "/at-dropoff", pilotUser, Step(task));
    await Mutate(async db => { (await db.Deliveries.FindAsync(createdId))!.DropoffCodeExpiresAt = DateTime.UtcNow.AddSeconds(-1); });
    await Send(post, taskUrl + "/deliver", pilotUser, Step(task, dropoffCode.GetProperty("code").GetString()), 409);
    dropoffCode = await Data(post, orderUrl + "/dropoff-code", customer);
    task = await Data(get, taskUrl, pilotUser);
    var deliveryRequest = Step(task, dropoffCode.GetProperty("code").GetString());
    async Task<int> FinishRace()
    {
        using var request = new HttpRequestMessage(post, taskUrl + "/deliver");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GenerateToken(pilotUser));
        request.Content = JsonContent.Create(deliveryRequest);
        using var response = await http.SendAsync(request); return (int)response.StatusCode;
    }
    var finishRace = await Task.WhenAll(FinishRace(), FinishRace());
    Check(finishRace.Any(x => x == 200) && finishRace.All(x => x is 200 or 409), "Concurrent completion requests produce one atomic delivery transition");
    await Data(post, taskUrl + "/deliver", pilotUser, deliveryRequest);
    await Send(get, taskUrl, pilotUser, null, 404);
    var released = await Data(get, "/api/Courier/my-availability", pilotUser);
    var customerDelivery = await Data(get, orderUrl, customer);
    Check(customerDelivery.GetProperty("status").GetString() == "Delivered" && !released.GetProperty("hasActiveAssignment").GetBoolean(), "Customer code completes delivery and releases courier reservation; expired codes are rejected");
    await using (var db = new AppDbContext(Options()))
    {
        var saved = (await db.Deliveries.FindAsync(createdId))!;
        Check(await db.DeliveryEvents.CountAsync(x => x.DeliveryId == createdId && x.EventType == "Delivered") == 1 && saved.PickupCodeHash == null && saved.DropoffCodeHash == null && saved.DeliveredAt != null && (await db.Orders.FindAsync(sourceOrder.Id))!.TotalPrice == 200,
            "Completion retries do not duplicate events; codes are cleared and order total is preserved");
    }
    // Heartbeat preserves both the offline setting and an active courier's break setting.
    var currentAvailability = await Data(get, "/api/Courier/my-availability", pilotUser);
    await Data(put, "/api/Courier/my-availability", pilotUser, new { isOnline = false, isAvailable = false, expectedVersion = currentAvailability.GetProperty("version").GetInt32() });
    var offlineHeartbeat = await Data(post, "/api/Courier/heartbeat", pilotUser);
    Check(!offlineHeartbeat.GetProperty("isOnline").GetBoolean(), "Heartbeat does not switch an offline courier online");
    await Online(pilotUser);
    var recoveryOrder = await SourceOrder("Ready");
    var recoveryDelivery = await Data(post, "/api/Admin/deliveries", admin, CreateDelivery(recoveryOrder.Id));
    var recoveryId = recoveryDelivery.GetProperty("id").GetInt64();
    var recoveryOffer = await Data(post, $"/api/Admin/deliveries/{recoveryId}/assignments", admin, Offer(pilotId));
    var recoveryTask = recoveryOffer.GetProperty("id").GetInt64();
    await Data(post, $"/api/Courier/assignments/{recoveryTask}/accept", pilotUser);
    var recoveryUrl = $"/api/Delivery/assignments/{recoveryTask}";
    var recoveryDetails = await Data(get, recoveryUrl, pilotUser);
    await Send(post, $"/api/Admin/deliveries/{recoveryId}/release", customer, new { expectedVersion = recoveryDetails.GetProperty("version").GetInt32(), reason = "Test" }, 403);
    await Data(post, $"/api/Admin/deliveries/{recoveryId}/release", admin, new { expectedVersion = recoveryDetails.GetProperty("version").GetInt32(), reason = "Courier cannot collect the order" });
    await Send(get, recoveryUrl, pilotUser, null, 404);
    var recoveryDispatch = (await Data(get, "/api/Admin/deliveries", admin)).EnumerateArray().Single(x => x.GetProperty("id").GetInt64() == recoveryId);
    recoveryOffer = await Data(post, $"/api/Admin/deliveries/{recoveryId}/assignments", admin, Offer(pilotId, recoveryDispatch.GetProperty("version").GetInt32()));
    recoveryTask = recoveryOffer.GetProperty("id").GetInt64();
    await Data(post, $"/api/Courier/assignments/{recoveryTask}/accept", pilotUser);
    recoveryUrl = $"/api/Delivery/assignments/{recoveryTask}";
    Check(true, "Admin release revokes the former assignment and permits reassignment without changing the order");
    recoveryDetails = await Data(get, recoveryUrl, pilotUser);
    await Send(post, recoveryUrl + "/return", pilotUser, new { expectedVersion = recoveryDetails.GetProperty("version").GetInt32(), reason = "Test" }, 409);
    recoveryDetails = await Data(post, recoveryUrl + "/at-pickup", pilotUser, Step(recoveryDetails));
    var recoveryCode = await Data(post, $"/api/Delivery/orders/{recoveryOrder.Id}/pickup-code", producerAccount);
    recoveryDetails = await Data(get, recoveryUrl, pilotUser);
    recoveryDetails = await Data(post, recoveryUrl + "/pickup", pilotUser, Step(recoveryDetails, recoveryCode.GetProperty("code").GetString()));
    await Send(post, $"/api/Admin/deliveries/{recoveryId}/release", admin, new { expectedVersion = recoveryDetails.GetProperty("version").GetInt32(), reason = "Test" }, 409);
    recoveryDetails = await Data(post, recoveryUrl + "/return", pilotUser, new { expectedVersion = recoveryDetails.GetProperty("version").GetInt32(), reason = "Customer unreachable; return to kitchen" });
    await Send(post, $"/api/Delivery/orders/{recoveryOrder.Id}/dropoff-code", customer, null, 409);
    await Send(post, $"/api/Delivery/orders/{recoveryOrder.Id}/return-code", customer, null, 404);
    var returnCode = await Data(post, $"/api/Delivery/orders/{recoveryOrder.Id}/return-code", producerAccount);
    recoveryDetails = await Data(get, recoveryUrl, pilotUser);
    var returnRequest = Step(recoveryDetails, returnCode.GetProperty("code").GetString());
    var returned = await Data(post, recoveryUrl + "/returned", pilotUser, returnRequest);
    await Data(post, recoveryUrl + "/returned", pilotUser, returnRequest);
    await using (var db = new AppDbContext(Options()))
        Check(returned.GetProperty("status").GetString() == "Returned" && (await db.Orders.FindAsync(recoveryOrder.Id))!.Status == "Cancelled" && await db.DeliveryEvents.CountAsync(x => x.DeliveryId == recoveryId && x.EventType == "Returned") == 1 && (await db.Deliveries.FindAsync(recoveryId))!.DeliveredAt == null,
            "Failed delivery returns to producer with a producer-only return code; retries are idempotent and never mark it delivered");
    // This request intentionally does not read courier endpoints, which also expire offers lazily.
    long pendingExpiryId;
    await using (var db = new AppDbContext(Options()))
        pendingExpiryId = await db.DeliveryAssignments.Where(x => x.Status == DeliveryAssignmentStatus.Offered).Select(x => x.Id).FirstAsync();
    await Mutate(async db => { (await db.DeliveryAssignments.FindAsync(pendingExpiryId))!.ExpiresAt = DateTime.UtcNow.AddSeconds(-1); });
    var expiredByWorker = false;
    for (var i = 0; i < 80; i++)
    {
        await using var db = new AppDbContext(Options());
        if ((await db.DeliveryAssignments.FindAsync(pendingExpiryId))!.Status == DeliveryAssignmentStatus.Expired) { expiredByWorker = true; break; }
        await Task.Delay(250);
    }
    Check(expiredByWorker, "Background worker releases expired offers without a courier refresh");
    var legacyOrder = await SourceOrder("Ready");
    var legacyHandoff = await Data(put, $"/api/ProducerOrder/{legacyOrder.Id}/out-for-delivery", producerAccount);
    await Data(put, $"/api/ProducerOrder/{legacyOrder.Id}/delivered", producerAccount);
    Check(!legacyHandoff.GetProperty("hasCourierDelivery").GetBoolean(), "Existing producer self-delivery orders retain their original workflow");
    await RoleWorkflowChecks.RunAsync(Options, Send, Check, admin, providerId, regionId);
    Console.WriteLine($"ALL {passed} API CHECKS PASSED");
}
catch
{
    // API logs contain synthetic fixture data only; keep failure diagnostics local.
    lock (log) Console.Error.WriteLine(string.Join(Environment.NewLine, log.ToString().Split('\n').TakeLast(90)));
    throw;
}
finally
{
    if (api != null && !api.HasExited) { api.Kill(entireProcessTree: true); await api.WaitForExitAsync(); }
    // The name is generated above, not accepted from input.
    MySqlConnection.ClearAllPools();
    await using var server = new MySqlConnection(serverConnection.ConnectionString);
    await server.OpenAsync();
    await new MySqlCommand($"DROP DATABASE IF EXISTS `{database}`;", server).ExecuteNonQueryAsync();
}
