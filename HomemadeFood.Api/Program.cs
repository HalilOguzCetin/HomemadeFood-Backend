using System.Security.Claims;
using System.Text;
using HomemadeFood.Api.Constants;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.DTOs.Common;
using HomemadeFood.Api.Helpers;
using HomemadeFood.Api.Infrastructure;
using HomemadeFood.Api.Interfaces;
using HomemadeFood.Api.Repositories;
using HomemadeFood.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using HomemadeFood.Api.Authorization;
using Microsoft.AspNetCore.Authorization;
using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------
// ZORUNLU YAPILANDIRMA KONTROLLERÝ
// ---------------------------------------------------------

var connectionString =
    builder.Configuration
        .GetConnectionString("DefaultConnection");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection deðeri bulunamadý. " +
        "Baðlantý bilgisini User Secrets veya uygulama ayarlarýna ekleyin.");
}

var jwtKey =
    builder.Configuration["Jwt:Key"];

var jwtIssuer =
    builder.Configuration["Jwt:Issuer"];

var jwtAudience =
    builder.Configuration["Jwt:Audience"];

if (string.IsNullOrWhiteSpace(jwtKey))
{
    throw new InvalidOperationException(
        "Jwt:Key deðeri bulunamadý. " +
        "JWT anahtarýný User Secrets içine ekleyin.");
}

if (string.IsNullOrWhiteSpace(jwtIssuer))
{
    throw new InvalidOperationException(
        "Jwt:Issuer deðeri bulunamadý.");
}

if (string.IsNullOrWhiteSpace(jwtAudience))
{
    throw new InvalidOperationException(
        "Jwt:Audience deðeri bulunamadý.");
}
var geocodingApiKey =
    builder.Configuration[
        "GoogleMaps:GeocodingApiKey"];

if (string.IsNullOrWhiteSpace(
        geocodingApiKey))
{
    throw new InvalidOperationException(
        "GoogleMaps:GeocodingApiKey deðeri bulunamadý. " +
        "Anahtarý User Secrets içine ekleyin.");
}



// ---------------------------------------------------------
// DOÐRULAMA KODU HASH ANAHTARI
// ---------------------------------------------------------

var verificationHashKey =
    builder.Configuration[
        "Verification:HashKey"];

if (string.IsNullOrWhiteSpace(
        verificationHashKey))
{
    throw new InvalidOperationException(
        "Verification:HashKey deðeri bulunamadý. " +
        "Anahtarý User Secrets içine ekleyin.");
}

byte[] verificationHashKeyBytes;

try
{
    verificationHashKeyBytes =
        Convert.FromBase64String(
            verificationHashKey);
}
catch (FormatException)
{
    throw new InvalidOperationException(
        "Verification:HashKey geçerli Base64 biçiminde olmalýdýr.");
}

if (verificationHashKeyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "Verification:HashKey en az 32 byte olmalýdýr.");
}

var jwtSigningKey =
    new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(jwtKey));

// ---------------------------------------------------------
// CONTROLLER VE API DAVRANIÞI
// ---------------------------------------------------------

builder.Services.AddControllers();

builder.Services.AddScoped<ICourierRepository, CourierRepository>();
builder.Services.AddScoped<ICourierService, CourierService>();

builder.Services.Configure<ApiBehaviorOptions>(
    options =>
    {
        options.InvalidModelStateResponseFactory =
            context =>
            {
                var errors =
                    context.ModelState
                        .Where(x =>
                            x.Value != null &&
                            x.Value.Errors.Count > 0)
                        .ToDictionary(
                            x => x.Key,
                            x => x.Value!.Errors
                                .Select(error =>
                                    string.IsNullOrWhiteSpace(
                                        error.ErrorMessage)
                                        ? "Geçersiz deðer gönderildi."
                                        : error.ErrorMessage)
                                .ToArray());

                var response =
                    new ApiResponse<object>
                    {
                        Success = false,

                        Code =
                            ApiResponseCodes
                                .ValidationError,

                        Message =
                            "Gönderilen bilgiler doðrulanamadý.",

                        Data = new
                        {
                            errors,

                            traceId =
                                context.HttpContext
                                    .TraceIdentifier
                        }
                    };

                return new BadRequestObjectResult(
                    response);
            };
    });

// ---------------------------------------------------------
// VERÝTABANI
// ---------------------------------------------------------

builder.Services.AddDbContext<AppDbContext>(
    options =>
        options.UseMySql(
            connectionString,
            ServerVersion.AutoDetect(
                connectionString)));

// ---------------------------------------------------------
// SERVÝSLER VE REPOSITORY KAYITLARI
// ---------------------------------------------------------

builder.Services.AddScoped<
    IAuthService,
    AuthService>();

builder.Services.AddScoped<
    IUserRepository,
    UserRepository>();

builder.Services.AddScoped<
    IVerificationChallengeRepository,
    VerificationChallengeRepository>();

builder.Services.AddScoped<
    IVerificationChallengeService,
    VerificationChallengeService>();

builder.Services.AddSingleton<
    IVerificationCodeService>(
        _ =>
            new VerificationCodeService(
                verificationHashKeyBytes));

builder.Services.AddScoped<
    IJwtTokenGenerator,
    JwtTokenGenerator>();

builder.Services.AddScoped<
    IProducerRepository,
    ProducerRepository>();

builder.Services.AddScoped<
    IProducerService,
    ProducerService>();


builder.Services.AddScoped<
    IProducerAvailabilityRepository,
    ProducerAvailabilityRepository>();

builder.Services.AddScoped<
    IProducerAvailabilityService,
    ProducerAvailabilityService>();

builder.Services.AddScoped<
    IProducerImageStorageService,
    ProducerImageStorageService>();

builder.Services.AddScoped<
    IAdminService,
    AdminService>();

builder.Services.AddScoped<
    IFoodRepository,
    FoodRepository>();

builder.Services.AddScoped<
    IFoodService,
    FoodService>();

builder.Services.AddScoped<
    IFoodImageStorageService,
    FoodImageStorageService>();

builder.Services.AddScoped<
    ICategoryRepository,
    CategoryRepository>();

builder.Services.AddScoped<
    ICategoryService,
    CategoryService>();

builder.Services.AddScoped<
    IFavoriteRepository,
    FavoriteRepository>();

builder.Services.AddScoped<
    IFavoriteService,
    FavoriteService>();

builder.Services.AddScoped<
    IAddressRepository,
    AddressRepository>();

builder.Services.AddScoped<
    IAddressService,
    AddressService>();
builder.Services.AddHttpClient<
    IGoogleGeocodingService,
    GoogleGeocodingService>(
        client =>
        {
            client.BaseAddress =
                new Uri(
                    "https://geocode.googleapis.com/");

            client.Timeout =
                TimeSpan.FromSeconds(10);
        });


builder.Services.AddScoped<
    ICartRepository,
    CartRepository>();

builder.Services.AddScoped<
    ICartService,
    CartService>();

builder.Services.AddScoped<
    IOrderRepository,
    OrderRepository>();

builder.Services.AddScoped<
    IOrderService,
    OrderService>();

builder.Services.AddScoped<
    IProducerOrderService,
    ProducerOrderService>();

builder.Services.AddScoped<
    IReviewRepository,
    ReviewRepository>();

builder.Services.AddScoped<
    IReviewService,
    ReviewService>();

builder.Services.AddScoped<
    IProducerCapacityService,
    ProducerCapacityService>();

builder.Services.AddScoped<
    IProducerRecommendationService,
    ProducerRecommendationService>();

builder.Services.AddScoped<
    IRecommendationAnalyticsService,
    RecommendationAnalyticsService>();
builder.Services.AddScoped<
    IAuthorizationHandler,
    ApprovedProducerAuthorizationHandler>();

builder.Services.AddSingleton<
    IAppClock,
    AppClock>();
builder.Services.AddSingleton<
    IEmailSender,
    DevelopmentEmailSender>();

builder.Services.AddSingleton<
    IPhoneNumberNormalizer,
    TurkishPhoneNumberNormalizer>();

builder.Services.AddSingleton<
    IPhoneVerificationSender,
    DevelopmentPhoneVerificationSender>();

// ---------------------------------------------------------
// GLOBAL HATA YÖNETÝMÝ
// ---------------------------------------------------------

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<
    GlobalExceptionHandler>();

// ---------------------------------------------------------
// JWT KÝMLÝK DOÐRULAMA
// ---------------------------------------------------------

builder.Services
    .AddAuthentication(
        options =>
        {
            options.DefaultAuthenticateScheme =
                JwtBearerDefaults
                    .AuthenticationScheme;

            options.DefaultChallengeScheme =
                JwtBearerDefaults
                    .AuthenticationScheme;
        })
    .AddJwtBearer(
        options =>
        {
            options.TokenValidationParameters =
                new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,

                    ValidIssuer =
                        jwtIssuer,

                    ValidAudience =
                        jwtAudience,

                    IssuerSigningKey =
                        jwtSigningKey,

                    /*
                     * Token süresi dolduðunda varsayýlan
                     * beþ dakikalýk toleransý kaldýrýr.
                     */
                    ClockSkew =
                        TimeSpan.Zero
                };

            options.Events =
                new JwtBearerEvents
                {
                    /*
                     * Token imzasý geçerli olsa bile
                     * kullanýcýnýn güncel durumu
                     * veritabanýndan kontrol edilir.
                     */
                    OnTokenValidated =
                        async context =>
                        {
                            var userIdValue =
                                context.Principal?
                                    .FindFirstValue(
                                        ClaimTypes
                                            .NameIdentifier);

                            if (!int.TryParse(
                                    userIdValue,
                                    out var userId))
                            {
                                context.Fail(
                                    "Token içindeki kullanýcý bilgisi geçersiz.");

                                return;
                            }

                            var dbContext =
                                context.HttpContext
                                    .RequestServices
                                    .GetRequiredService<
                                        AppDbContext>();

                            var user =
                                await dbContext.Users
                                    .AsNoTracking()
                                    .FirstOrDefaultAsync(
                                        x => x.Id == userId,
                                        context.HttpContext
                                            .RequestAborted);


                            if (user == null ||
                                !user.IsActive)
                            {
                                context.Fail(
                                    "Kullanýcý bulunamadý veya hesap pasif.");

                                return;
                            }

                            var tokenRole =
                                context.Principal?
                                    .FindFirstValue(
                                        ClaimTypes.Role);

                            if (!string.Equals(
                                    tokenRole,
                                    user.Role,
                                    StringComparison
                                        .Ordinal))
                            {
                                context.Fail(
                                    "Kullanýcýnýn rolü deðiþti. Yeniden giriþ yapýlmalýdýr.");

                                return;
                            }
                            var tokenVersionValue =
    context.Principal?
        .FindFirstValue(
            JwtTokenGenerator
                .TokenVersionClaim);

                            if (
                                !int.TryParse(
                                    tokenVersionValue,
                                    out var tokenVersion) ||
                                tokenVersion != user.TokenVersion
                            )
                            {
                                context.Fail(
                                    "Oturum sürümü geçersiz. Yeniden giriþ yapýlmalýdýr.");

                                return;
                            }
                        },

                    /*
                     * Giriþ yapýlmamýþ veya token
                     * geçersiz olduðunda standart 401 cevabý.
                     */
                    OnChallenge =
                        async context =>
                        {
                            context.HandleResponse();

                            if (context.Response
                                .HasStarted)
                            {
                                return;
                            }

                            context.Response.StatusCode =
                                StatusCodes
                                    .Status401Unauthorized;

                            context.Response.ContentType =
                                "application/json; charset=utf-8";

                            var response =
                                ApiResponse<object>.Fail(
                                    ApiResponseCodes
                                        .Unauthorized,

                                    "Bu iþlem için giriþ yapmanýz gerekiyor veya oturumunuz geçersiz.");

                            await context.Response
                                .WriteAsJsonAsync(
                                    response);
                        },

                    /*
                     * Kullanýcý giriþ yapmýþ olsa bile
                     * rolü yetmiyorsa standart 403 cevabý.
                     */
                    OnForbidden =
                        async context =>
                        {
                            if (context.Response
                                .HasStarted)
                            {
                                return;
                            }

                            context.Response.StatusCode =
                                StatusCodes
                                    .Status403Forbidden;

                            context.Response.ContentType =
                                "application/json; charset=utf-8";

                            var response =
                                ApiResponse<object>.Fail(
                                    ApiResponseCodes
                                        .Forbidden,

                                    "Bu iþlem için gerekli yetkiye sahip deðilsiniz.");

                            await context.Response
                                .WriteAsJsonAsync(
                                    response);
                        }
                };
        });

builder.Services.AddAuthorization(
    options =>
    {
        options.AddPolicy(
            AuthorizationPolicies.ApprovedProducer,
            policy =>
            {
                policy.RequireAuthenticatedUser();

                policy.AddRequirements(
                    new ApprovedProducerRequirement());
            });
    });

// ---------------------------------------------------------
// SWAGGER
// ---------------------------------------------------------

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(
    options =>
    {
        options.AddSecurityDefinition(
            "Bearer",
            new OpenApiSecurityScheme
            {
                Name =
                    "Authorization",

                Type =
                    SecuritySchemeType.Http,

                Scheme =
                    "bearer",

                BearerFormat =
                    "JWT",

                In =
                    ParameterLocation.Header,

                Description =
                    "JWT token deðerini giriniz."
            });

        options.AddSecurityRequirement(
            new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference =
                            new OpenApiReference
                            {
                                Type =
                                    ReferenceType
                                        .SecurityScheme,

                                Id =
                                    "Bearer"
                            }
                    },

                    Array.Empty<string>()
                }
            });
    });

// ---------------------------------------------------------
// UYGULAMA
// ---------------------------------------------------------
// ---------------------------------------------------------
// RATE LIMITING
// ---------------------------------------------------------

builder.Services.AddRateLimiter(
    options =>
    {
        options.RejectionStatusCode =
            StatusCodes.Status429TooManyRequests;

        /*
         * Login limiti IP adresine göre uygulanýr.
         *
         * Her IP adresi için:
         * 1 dakika içinde en fazla 10 login isteði.
         */
        options.AddPolicy(
            RateLimitPolicies.Login,

            httpContext =>
                RateLimitPartition
                    .GetFixedWindowLimiter(
                        partitionKey:
                            httpContext.Connection
                                .RemoteIpAddress
                                ?.ToString()
                            ?? "unknown",

                        factory: _ =>
                            new FixedWindowRateLimiterOptions
                            {
                                PermitLimit =
                                    10,

                                Window =
                                    TimeSpan
                                        .FromMinutes(1),

                                QueueLimit =
                                    0,

                                QueueProcessingOrder =
                                    QueueProcessingOrder
                                        .OldestFirst,

                                AutoReplenishment =
                                    true
                            }));
        options.AddPolicy(
    RateLimitPolicies
        .EmailVerificationResend,

    httpContext =>
        RateLimitPartition
            .GetFixedWindowLimiter(
                partitionKey:
                    httpContext.Connection
                        .RemoteIpAddress
                        ?.ToString()
                    ?? "unknown",

                factory: _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit =
                            5,

                        Window =
                            TimeSpan
                                .FromMinutes(10),

                        QueueLimit =
                            0,

                        QueueProcessingOrder =
                            QueueProcessingOrder
                                .OldestFirst,

                        AutoReplenishment =
                            true
                    }));

        options.AddPolicy(
            RateLimitPolicies
                .PasswordResetRequest,

            httpContext =>
                RateLimitPartition
                    .GetFixedWindowLimiter(
                        partitionKey:
                            httpContext.Connection
                                .RemoteIpAddress
                                ?.ToString()
                            ?? "unknown",

                        factory: _ =>
                            new FixedWindowRateLimiterOptions
                            {
                                PermitLimit =
                                    5,

                                Window =
                                    TimeSpan
                                        .FromMinutes(10),

                                QueueLimit =
                                    0,

                                QueueProcessingOrder =
                                    QueueProcessingOrder
                                        .OldestFirst,

                                AutoReplenishment =
                                    true
                            }));

        options.AddPolicy(
            RateLimitPolicies
                .PasswordResetConfirm,

            httpContext =>
                RateLimitPartition
                    .GetFixedWindowLimiter(
                        partitionKey:
                            httpContext.Connection
                                .RemoteIpAddress
                                ?.ToString()
                            ?? "unknown",

                        factory: _ =>
                            new FixedWindowRateLimiterOptions
                            {
                                PermitLimit =
                                    10,

                                Window =
                                    TimeSpan
                                        .FromMinutes(10),

                                QueueLimit =
                                    0,

                                QueueProcessingOrder =
                                    QueueProcessingOrder
                                        .OldestFirst,

                                AutoReplenishment =
                                    true
                            }));

        options.AddPolicy(
            RateLimitPolicies
                .PhoneVerificationRequest,

            httpContext =>
                RateLimitPartition
                    .GetFixedWindowLimiter(
                        partitionKey:
                            httpContext.User
                                .FindFirstValue(
                                    ClaimTypes
                                        .NameIdentifier)
                            ?? httpContext.Connection
                                .RemoteIpAddress
                                ?.ToString()
                            ?? "unknown",

                        factory: _ =>
                            new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = 5,

                                Window =
                                    TimeSpan
                                        .FromMinutes(10),

                                QueueLimit = 0,

                                QueueProcessingOrder =
                                    QueueProcessingOrder
                                        .OldestFirst,

                                AutoReplenishment = true
                            }));

        options.AddPolicy(
            RateLimitPolicies
                .PhoneVerificationConfirm,

            httpContext =>
                RateLimitPartition
                    .GetFixedWindowLimiter(
                        partitionKey:
                            httpContext.User
                                .FindFirstValue(
                                    ClaimTypes
                                        .NameIdentifier)
                            ?? httpContext.Connection
                                .RemoteIpAddress
                                ?.ToString()
                            ?? "unknown",

                        factory: _ =>
                            new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = 10,

                                Window =
                                    TimeSpan
                                        .FromMinutes(10),

                                QueueLimit = 0,

                                QueueProcessingOrder =
                                    QueueProcessingOrder
                                        .OldestFirst,

                                AutoReplenishment = true
                            }));

        options.OnRejected =
            async (
                context,
                cancellationToken) =>
            {
                var response =
                    context.HttpContext
                        .Response;

                response.StatusCode =
                    StatusCodes
                        .Status429TooManyRequests;

                response.ContentType =
                    "application/json; charset=utf-8";

                /*
                 * Rate limiter bekleme süresi bilgisi
                 * ürettiyse Retry-After baþlýðýna ekle.
                 */
                if (
                    context.Lease.TryGetMetadata(
                        MetadataName.RetryAfter,
                        out var retryAfter)
                )
                {
                    var retryAfterSeconds =
                        Math.Max(
                            1,
                            (int)Math.Ceiling(
                                retryAfter
                                    .TotalSeconds));

                    response.Headers[
                        "Retry-After"
                    ] =
                        retryAfterSeconds
                            .ToString(
                                NumberFormatInfo
                                    .InvariantInfo);
                }

                var apiResponse =
                    ApiResponse<object>.Fail(
                        "RATE_LIMIT_EXCEEDED",

                        "Çok fazla istek gönderildi. Lütfen kýsa bir süre sonra tekrar deneyin.");

                await response.WriteAsJsonAsync(
                    apiResponse,
                    cancellationToken);
            };
    });
var app =
    builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseExceptionHandler();
app.UseHttpsRedirection();

/*
 * wwwroot/uploads/foods altýndaki yemek fotoðraflarýný
 * /uploads/foods/... URL'leri üzerinden eriþilebilir yapar.
 */
app.UseStaticFiles();

app.UseRouting();

app.UseRateLimiter();

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

app.Run();