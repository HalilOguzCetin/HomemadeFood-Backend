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
using Microsoft.Extensions.Configuration;
using MySqlConnector;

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
    await using (var db = new AppDbContext(Options())) await db.Database.MigrateAsync();
    var admin = new User { FullName = "Test Admin", Email = "admin@courier.test", Phone = "+905550000001", PasswordHash = "TEST-ONLY", Role = "Admin" };
    var user1 = new User { FullName = "Courier One", Email = "one@courier.test", Phone = "+905550000002", PasswordHash = "TEST-ONLY" };
    var user2 = new User { FullName = "Courier Two", Email = "two@courier.test", Phone = "+905550000003", PasswordHash = "TEST-ONLY" };
    var customer = new User { FullName = "Test Customer", Email = "customer@courier.test", Phone = "+905550000004", PasswordHash = "TEST-ONLY" };
    var provider = new DeliveryProvider { Name = "TEST ONLY", IsActive = true };
    var area1 = new ServiceArea { Code = "TEST-1", Name = "Test 1", City = "Istanbul", BoundaryGeoJson = "{}", IsActive = true };
    var area2 = new ServiceArea { Code = "TEST-2", Name = "Test 2", City = "Istanbul", BoundaryGeoJson = "{}", IsActive = true };
    var producer = new ProducerProfile { User = admin, BusinessName = "Test Kitchen", Address = "Test", IsApproved = true };
    await Mutate(async db => { db.AddRange(admin, user1, user2, customer, provider, area1, area2, producer); await Task.CompletedTask; });
    await Mutate(async db => { db.DeliveryProviderServiceAreas.AddRange(new DeliveryProviderServiceArea { DeliveryProviderId = provider.Id, ServiceAreaId = area1.Id, IsActive = true }, new DeliveryProviderServiceArea { DeliveryProviderId = provider.Id, ServiceAreaId = area2.Id, IsActive = true }); await Task.CompletedTask; });
    var orders = Enumerable.Range(0, 8).Select(_ => new Order { CustomerId = customer.Id, ProducerProfileId = producer.Id, Status = "Preparing", DeliveryAddress = "Test", DeliveryLatitude = 41, DeliveryLongitude = 29 }).ToArray();
    await Mutate(async db => { db.Orders.AddRange(orders); await Task.CompletedTask; });
    var deliveries = orders.Select((o, i) => new Delivery { OrderId = o.Id, DeliveryProviderId = provider.Id, ServiceAreaId = i == 2 ? area2.Id : area1.Id, PickupAddress = "Test", DropoffAddress = "Test" }).ToArray();
    await Mutate(async db => { db.Deliveries.AddRange(deliveries); await Task.CompletedTask; });
    var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Path.GetDirectoryName(apiDll)!, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
    start.ArgumentList.Add(apiDll); start.ArgumentList.Add("--urls"); start.ArgumentList.Add($"http://127.0.0.1:{port}");
    start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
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
