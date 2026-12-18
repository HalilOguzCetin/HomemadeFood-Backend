using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

// Temporary real API + MySQL fixture for Android instrumentation. Never uses the
// application database. The state file contains ONLY disposable test credentials.
internal static class DeviceFixture
{
    public static async Task RunAsync(string[] args)
    {
        string Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : throw new ArgumentException(name); }
        var dll = Arg("--api-dll"); var stateFile = Arg("--state-file"); var stopFile = Arg("--stop-file");
        var root = Environment.GetEnvironmentVariable("TEST_MYSQL_CONNECTION") ?? throw new InvalidOperationException("TEST_MYSQL_CONNECTION required");
        var database = "hf_pixel7_test_" + Guid.NewGuid().ToString("N");
        var serverConnection = new MySqlConnectionStringBuilder(root) { Database = "" };
        var connection = new MySqlConnectionStringBuilder(root) { Database = database };
        var options = new DbContextOptionsBuilder<AppDbContext>().UseMySql(connection.ConnectionString, new MySqlServerVersion(new Version(8, 0, 0))).Options;
        Process? api = null; var created = false;
        try
        {
            if (File.Exists(stateFile) || File.Exists(stopFile)) throw new InvalidOperationException("Use fresh state and stop file paths.");
            await using (var server = new MySqlConnection(serverConnection.ConnectionString))
            { await server.OpenAsync(); await new MySqlCommand($"CREATE DATABASE `{database}` CHARACTER SET utf8mb4;", server).ExecuteNonQueryAsync(); created = true; }
            await using var db = new AppDbContext(options);
            await db.Database.MigrateAsync();
            var password = "Pixel7!Aa" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
            User User(string name, string email, string phone, string role = "Customer") => new() {
                FullName = name, Email = email, Phone = phone, Role = role, PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                IsActive = true, IsEmailVerified = true, EmailVerifiedAt = DateTime.UtcNow,
                IsPhoneVerified = true, PhoneVerifiedAt = DateTime.UtcNow, NormalizedPhone = phone
            };
            var admin = User("Pixel7 Yönetici", "admin@pixel7.test", "+905550010001", "Admin");
            var courier = User("Pixel7 Kurye", "courier@pixel7.test", "+905550010002");
            var producerUser = User("Pixel7 Üretici", "producer@pixel7.test", "+905550010003");
            var customer = User("Pixel7 Müşteri", "customer@pixel7.test", "+905550010004");
            var provider = new DeliveryProvider { Name = "Pixel7 Pilot Sağlayıcı", IsActive = true };
            var area = new ServiceArea { Code = "PIXEL7", Name = "Pixel7 İstanbul Test Bölgesi", City = "İstanbul", IsActive = true,
                BoundaryGeoJson = "{\"type\":\"Polygon\",\"coordinates\":[[[28.95,40.98],[29.10,40.98],[29.10,41.08],[28.95,41.08],[28.95,40.98]]]}" };
            var producer = new ProducerProfile { User = producerUser, BusinessName = "Pixel7 Test Mutfağı", Description = "Sadece geçici emülatör testi için mutfak.",
                Address = "İstanbul Üsküdar Test Sokak No: 1", City = "İstanbul", District = "Üsküdar", Neighborhood = "Test", Street = "Test Sokak", BuildingNo = "1",
                Latitude = 41.02, Longitude = 29.04, IsApproved = true, VerificationStatus = "Approved", DailyCapacity = 100, RemainingCapacity = 100 };
            var food = new Food { ProducerProfile = producer, Category = new Category { Name = "Pixel7 Test Yemekleri" }, Name = "Pixel7 Test Çorbası",
                Description = "Geçici test yemeği", Ingredients = "Test malzemeleri", Price = 200, DailyCapacity = 100 };
            db.AddRange(admin, courier, customer, provider, area, food);
            db.Add(new Address { User = customer, Title = "Pixel7 Test Adresi", FullAddress = "İstanbul Üsküdar Test Sokak No: 2",
                City = "İstanbul", District = "Üsküdar", Neighborhood = "Test", Street = "Test Sokak", BuildingNo = "2",
                Latitude = 41.025, Longitude = 29.045, IsDefault = true });
            await db.SaveChangesAsync();
            var profile = new CourierProfile { UserId = courier.Id, DeliveryProviderId = provider.Id, VehicleType = "Motorcycle", VehiclePlate = "PIXEL7", HasThermalBag = true };
            db.CourierProfiles.Add(profile);
            db.CourierAvailabilities.Add(new CourierAvailability { CourierProfile = profile });
            db.CourierServiceAreas.Add(new CourierServiceArea { CourierProfile = profile, ServiceAreaId = area.Id, IsActive = true });
            db.DeliveryProviderServiceAreas.Add(new DeliveryProviderServiceArea { DeliveryProviderId = provider.Id, ServiceAreaId = area.Id, IsActive = true });
            var order = new Order { CustomerId = customer.Id, ProducerProfileId = producer.Id, Status = "Ready", TotalPrice = 200,
                DeliveryAddressTitle = "Pixel7 Test Adresi", DeliveryAddress = "İstanbul Üsküdar Test Sokak No: 2", DeliveryLatitude = 41.025, DeliveryLongitude = 29.045 };
            order.OrderItems.Add(new OrderItem { Food = food, FoodName = food.Name, UnitTypeSnapshot = "Portion", Quantity = 1, UnitPrice = 200, TotalPrice = 200 });
            var returnOrder = new Order { CustomerId = customer.Id, ProducerProfileId = producer.Id, Status = "Ready", TotalPrice = 200,
                DeliveryAddressTitle = "Pixel7 İade Testi", DeliveryAddress = "İstanbul Üsküdar Test Sokak No: 3", DeliveryLatitude = 41.025, DeliveryLongitude = 29.045 };
            returnOrder.OrderItems.Add(new OrderItem { Food = food, FoodName = food.Name, UnitTypeSnapshot = "Portion", Quantity = 1, UnitPrice = 200, TotalPrice = 200 });
            var incidentOrder = new Order { CustomerId = customer.Id, ProducerProfileId = producer.Id, Status = "Ready", TotalPrice = 200,
                CustomerNote = "Pixel7 teslimat notu", DeliveryAddressTitle = "Pixel7 Güvenlik Testi", DeliveryAddress = "İstanbul Üsküdar Test Sokak No: 4", DeliveryLatitude = 41.025, DeliveryLongitude = 29.045 };
            incidentOrder.OrderItems.Add(new OrderItem { Food = food, FoodName = food.Name, UnitTypeSnapshot = "Portion", Quantity = 1, UnitPrice = 200, TotalPrice = 200 });
            db.Orders.AddRange(order, returnOrder, incidentOrder); await db.SaveChangesAsync();
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Path.GetDirectoryName(dll)!, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(dll); start.ArgumentList.Add("--urls"); start.ArgumentList.Add($"http://127.0.0.1:{port}");
            start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
            start.Environment["Delivery__DemoEnabled"] = "true";
            start.Environment["ConnectionStrings__DefaultConnection"] = connection.ConnectionString;
            start.Environment["Jwt__Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            start.Environment["Jwt__Issuer"] = "Pixel7Tests"; start.Environment["Jwt__Audience"] = "Pixel7Tests";
            start.Environment["Verification__HashKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            start.Environment["GoogleMaps__GeocodingApiKey"] = "not-used-by-device-test";
            start.Environment["Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command"] = "Warning";
            api = Process.Start(start) ?? throw new Exception("Device API did not start");
            api.OutputDataReceived += (_, _) => { }; api.ErrorDataReceived += (_, _) => { }; api.BeginOutputReadLine(); api.BeginErrorReadLine();
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            var ready = false;
            for (var i = 0; i < 80; i++) { try { using var response = await http.GetAsync($"http://127.0.0.1:{port}/swagger/v1/swagger.json"); if (response.IsSuccessStatusCode) { ready = true; break; } } catch (HttpRequestException) { } await Task.Delay(150); }
            if (!ready) throw new Exception("Device API not ready");
            await File.WriteAllTextAsync(stateFile, JsonSerializer.Serialize(new { port, password, adminEmail = admin.Email, courierEmail = courier.Email,
                producerEmail = producerUser.Email, customerEmail = customer.Email, orderId = order.Id, returnOrderId = returnOrder.Id, incidentOrderId = incidentOrder.Id,
                courierId = profile.Id, courierUserId = courier.Id, providerId = provider.Id, areaId = area.Id }));
            Console.WriteLine("PIXEL7_FIXTURE_READY — isolated test database and API ready.");
            while (!File.Exists(stopFile)) await Task.Delay(500);
        }
        finally
        {
            if (api != null && !api.HasExited) { api.Kill(entireProcessTree: true); await api.WaitForExitAsync(); }
            if (created) {
                MySqlConnection.ClearAllPools();
                await using var server = new MySqlConnection(serverConnection.ConnectionString); await server.OpenAsync();
                await new MySqlCommand($"DROP DATABASE IF EXISTS `{database}`;", server).ExecuteNonQueryAsync();
            }
            if (File.Exists(stateFile)) File.Delete(stateFile);
            Console.WriteLine("PIXEL7_FIXTURE_CLEANED — disposable database removed.");
        }
    }
}
