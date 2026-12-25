using System.Data;
using HomemadeFood.Api.Constants;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.DTOs.Order;
using HomemadeFood.Api.Interfaces;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using OrderEntity = HomemadeFood.Api.Entities.Order;
using OrderItemEntity = HomemadeFood.Api.Entities.OrderItem;

namespace HomemadeFood.Api.Services
{
    public class OrderService : IOrderService
    {
        private readonly IOrderRepository _orderRepository;
        private readonly ICartRepository _cartRepository;
        private readonly IAddressRepository _addressRepository;

        private readonly IAppClock _appClock;

        private readonly IProducerAvailabilityService
            _producerAvailabilityService;

        private readonly AppDbContext _dbContext;

        public OrderService(
            IOrderRepository orderRepository,
            ICartRepository cartRepository,
            IAddressRepository addressRepository,
            IAppClock appClock,
            IProducerAvailabilityService
                producerAvailabilityService,
            AppDbContext dbContext)
        {
            _orderRepository = orderRepository;
            _cartRepository = cartRepository;
            _addressRepository = addressRepository;

            _appClock = appClock;

            _producerAvailabilityService =
                producerAvailabilityService;

            _dbContext = dbContext;
        }

        public async Task<bool>
            IsPhoneVerifiedForOrderAsync(
                int customerId)
        {
            if (customerId <= 0)
            {
                return false;
            }

            return await _dbContext.Users
                .AsNoTracking()
                .AnyAsync(user =>
                    user.Id == customerId &&
                    user.IsActive &&
                    user.Role == UserRoles.Customer &&
                    user.IsPhoneVerified &&
                    user.PhoneVerifiedAt.HasValue &&
                    user.NormalizedPhone != null &&
                    user.NormalizedPhone != "");
        }

        public async Task<OrderResponse?> CreateOrderAsync(int customerId, CreateOrderRequest request)
        {
            // Sepet ve yemek kilitleri, sipariş kaydı ve sepetin silinmesi
            // aynı transaction içinde. Başarısız dönüşte Dispose geri alır.
            await using var transaction = await _dbContext.Database
                .BeginTransactionAsync(IsolationLevel.ReadCommitted);
            try
            {
                var result = await CreateOrderCoreAsync(customerId, request);
                if (result != null) await transaction.CommitAsync();
                return result;
            }
            catch (DbUpdateConcurrencyException) { return null; }
            catch (Exception ex) when (IsWriteConflict(ex)) { return null; }
        }
        private static bool IsWriteConflict(Exception ex)
        {
            for (Exception? current = ex; current != null; current = current.InnerException)
                if (current is MySqlException { Number: 1062 or 1205 or 1213 }) return true;
            return false;
        }

        private async Task<OrderResponse?> CreateOrderCoreAsync(
            int customerId,
            CreateOrderRequest request)
        {
            var hasVerifiedPhone =
                await IsPhoneVerifiedForOrderAsync(
                    customerId);

            if (!hasVerifiedPhone)
            {
                return null;
            }

            var address =
                await _addressRepository
                    .GetByIdAndUserIdAsync(
                        request.AddressId,
                        customerId);

            if (address == null)
            {
                return null;
            }

            // Aynı sepet için ikinci ödeme, ilk işlemin sonucunu bekler.
            var carts = await _dbContext.Carts
                .FromSqlInterpolated($"SELECT * FROM `Carts` WHERE `UserId` = {customerId} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync();
            if (carts.Count != 1)
            {
                return null;
            }

            var cart =
                await _cartRepository
                    .GetForOrderCreationAsync(
                        customerId);

            if (cart == null ||
                cart.Items.Count == 0)
            {
                return null;
            }

            var producer =
                cart.ProducerProfile;

            if (!producer.IsApproved ||
                !producer.IsAvailable ||
                producer.VerificationStatus !=
                ProducerVerificationStatuses.Approved)
            {
                return null;
            }

            var isProducerCurrentlyOpen =
                await _producerAvailabilityService
                    .IsProducerCurrentlyOpenAsync(
                        cart.ProducerProfileId);

            if (!isProducerCurrentlyOpen)
            {
                return null;
            }

            var hasInvalidItem =
                cart.Items.Any(
                    item =>
                        item.Quantity <= 0 ||

                        !item.Food.IsAvailable ||

                        !item.Food.Category.IsActive ||

                        item.Food.ProducerProfileId !=
                        cart.ProducerProfileId ||

                        !string.Equals(
                            item.UnitTypeSnapshot,
                            item.Food.UnitType,
                            StringComparison.Ordinal));

            if (hasInvalidItem)
            {
                return null;
            }

            // Minimum ön süre bütün sepet için değerlendirilir.
            // Örneğin 60 ve 180 dakikalık iki yemek varsa,
            // talep edilen teslimat en az 180 dakika sonrası olmalıdır.
            var minimumLeadTimeMinutes =
                cart.Items.Max(item =>
                    item.Food.MinimumOrderLeadTimeMinutes);

            var orderCreatedAtUtc = _appClock.UtcNow;
            var requestedDeliveryAtUtc = request.RequestedDeliveryAtUtc;

            if (requestedDeliveryAtUtc.HasValue)
            {
                // 'Z' ile gönderilmeyen yerel veya belirsiz saatleri
                // sessizce UTC kabul etmek zaman kaymasına yol açar.
                if (requestedDeliveryAtUtc.Value.Kind != DateTimeKind.Utc)
                {
                    return null;
                }

                var earliestDeliveryAtUtc = orderCreatedAtUtc
                    .AddMinutes(Math.Max(0, minimumLeadTimeMinutes));

                if (requestedDeliveryAtUtc.Value <= orderCreatedAtUtc ||
                    requestedDeliveryAtUtc.Value < earliestDeliveryAtUtc)
                {
                    return null;
                }
            }
            else if (minimumLeadTimeMinutes > 0)
            {
                // Ön süre isteyen yemek anlık sipariş edilemez.
                return null;
            }

            int? recommendationSearchId = null;

            decimal suitabilityScore = 0;

            if (cart.RecommendationSearchId.HasValue)
            {
                var searchRecord =
                    await _dbContext
                        .RecommendationSearches
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            x =>
                                x.Id ==
                                cart.RecommendationSearchId.Value &&

                                x.CustomerUserId ==
                                customerId);

                if (searchRecord == null ||
                    !searchRecord.SelectedFoodId.HasValue ||
                    !searchRecord
                        .SelectedProducerProfileId
                        .HasValue ||
                    !searchRecord.SelectedAtUtc.HasValue)
                {
                    return null;
                }

                if (searchRecord
                        .SelectedProducerProfileId
                        .Value !=
                    cart.ProducerProfileId)
                {
                    return null;
                }

                var selectedFoodIsInCart =
                    cart.Items.Any(
                        item =>
                            item.FoodId ==
                            searchRecord
                                .SelectedFoodId
                                .Value);

                if (!selectedFoodIsInCart)
                {
                    return null;
                }

                var selectedCandidate =
                    await _dbContext
                        .RecommendationCandidates
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            candidate =>
                                candidate
                                    .RecommendationSearchId ==
                                searchRecord.Id &&

                                candidate.FoodId ==
                                searchRecord
                                    .SelectedFoodId
                                    .Value &&

                                candidate.ProducerProfileId ==
                                searchRecord
                                    .SelectedProducerProfileId
                                    .Value);

                if (selectedCandidate == null)
                {
                    return null;
                }

                recommendationSearchId =
                    searchRecord.Id;

                suitabilityScore =
                    Math.Round(
                        (decimal)
                        selectedCandidate.TotalScore,
                        2);
            }

            // Planli sipariste teslimat gunu, anlik sipariste
            // siparisin olusturuldugu Turkiye takvim gunu esastir.
            var capacityDate = requestedDeliveryAtUtc.HasValue
                ? _appClock.GetTurkeyDate(requestedDeliveryAtUtc.Value)
                : _appClock.GetTurkeyDate(orderCreatedAtUtc);

            // Son gun DateOnly.AddDays(1) icin gecerli degildir.
            if (capacityDate == DateOnly.MaxValue)
            {
                return null;
            }

            var lockedFoods =
                await FoodCapacityReservation.TryValidateAsync(
                    _dbContext,
                    cart.Items,
                    cart.ProducerProfileId,
                    capacityDate);

            if (lockedFoods == null)
            {
                return null;
            }

            // Producer, sepet yuklendikten sonra minimum on sureyi
            // artirmis olabilir. Kilitli guncel yemek kaydina gore
            // sureyi tekrar dogruluyoruz.
            var currentMinimumLeadTimeMinutes =
                cart.Items.Max(item =>
                    lockedFoods[item.FoodId].MinimumOrderLeadTimeMinutes);

            var nowForValidation = _appClock.UtcNow;
            var insufficientLeadTime = requestedDeliveryAtUtc.HasValue
                ? requestedDeliveryAtUtc.Value < nowForValidation
                    .AddMinutes(Math.Max(0, currentMinimumLeadTimeMinutes))
                : currentMinimumLeadTimeMinutes > 0;

            if (insufficientLeadTime)
            {
                return null;
            }

            // Isim/fiyat snapshotlari kilit altindaki
            // guncel yemek degerlerinden alinir.
            var totalPrice =
                cart.Items.Sum(item =>
                    lockedFoods[item.FoodId].Price * item.Quantity);

            var now = orderCreatedAtUtc;

            var order =
                new OrderEntity
                {
                    CustomerId =
                        customerId,

                    ProducerProfileId =
                        producer.Id,

                    ProducerProfile =
                        producer,

                    RecommendationSearchId =
                        recommendationSearchId,

                    DeliveryAddressTitle =
                        address.Title,

                    DeliveryAddress =
                        address.FullAddress,

                    DeliveryLatitude =
                        address.Latitude,

                    DeliveryLongitude =
                        address.Longitude,

                    PaymentMethod =
                        request.PaymentMethod.Trim(),

                    CustomerNote =
                        request.CustomerNote?.Trim()
                        ?? string.Empty,

                    RequestedDeliveryAtUtc = requestedDeliveryAtUtc,

                    TotalPrice =
                        totalPrice,

                    Status =
                        OrderStatuses.Pending,

                    SuitabilityScore =
                        suitabilityScore,

                    CreatedAt =
                        now,

                    StatusUpdatedAt =
                        now
                };

            foreach (var cartItem in cart.Items)
            {
                var lockedFood = lockedFoods[cartItem.FoodId];
                var unitPrice = lockedFood.Price;

                order.OrderItems.Add(
                    new OrderItemEntity
                    {
                        FoodId =
                            cartItem.FoodId,

                        FoodName =
                            lockedFood.Name,

                        Quantity =
                            cartItem.Quantity,

                        UnitTypeSnapshot =
                            cartItem.UnitTypeSnapshot,

                        UnitPrice =
                            unitPrice,

                        TotalPrice =
                            unitPrice *
                            cartItem.Quantity
                    });
            }

            await _orderRepository
                .AddAsync(order);

            _cartRepository.Remove(cart);

            await _orderRepository.SaveChangesAsync();
            return MapToResponse(order);
        }

        public async Task<List<OrderResponse>>
            GetMyOrdersAsync(
                int customerId)
        {
            var orders =
                await _orderRepository
                    .GetByCustomerIdAsync(
                        customerId);

            var courierOrders = await _orderRepository.GetCourierOrderIdsAsync(orders.Select(x => x.Id));
            return orders
                .Select(order => MapToResponse(order, courierOrders.Contains(order.Id)))
                .ToList();
        }

        public async Task<OrderResponse?>
            GetMyOrderByIdAsync(
                int customerId,
                int orderId)
        {
            var order =
                await _orderRepository
                    .GetByIdAndCustomerIdAsync(
                        orderId,
                        customerId);

            if (order == null)
            {
                return null;
            }

            return MapToResponse(order, await _orderRepository.HasCourierDeliveryAsync(order.Id));
        }

        public async Task<OrderResponse?>
            CancelOrderAsync(
                int customerId,
                int orderId)
        {
            var order =
                await _orderRepository
                    .GetTrackedByIdAndCustomerIdAsync(
                        orderId,
                        customerId);

            if (order == null)
            {
                return null;
            }

            if (!string.Equals(
                    order.Status,
                    OrderStatuses.Pending,
                    StringComparison.Ordinal))
            {
                return null;
            }

            // Kapasite ayrica tutulan sayac degil,
            // aktif siparislerden turetiliyor. Cancelled
            // statusu sonraki sorgularda kapasiteyi bosaltir.

            order.Status =
                OrderStatuses.Cancelled;

            order.StatusUpdatedAt =
                _appClock.UtcNow;

            order.StatusVersion++;

            try
            {
                await _orderRepository
                    .SaveChangesAsync();

                return MapToResponse(order);
            }
            catch (DbUpdateConcurrencyException)
            {
                return null;
            }
        }

        private static OrderResponse MapToResponse(
            OrderEntity order, bool hasCourierDelivery = false)
        {
            return new OrderResponse
            {
                HasCourierDelivery = hasCourierDelivery,
                OrderId =
                    order.Id,

                ProducerProfileId =
                    order.ProducerProfileId,

                BusinessName =
                    order.ProducerProfile.BusinessName,

                RecommendationSearchId =
                    order.RecommendationSearchId,

                SuitabilityScore =
                    order.SuitabilityScore,

                DeliveryAddressTitle =
                    order.DeliveryAddressTitle,

                DeliveryAddress =
                    order.DeliveryAddress,

                DeliveryLatitude =
                    order.DeliveryLatitude,

                DeliveryLongitude =
                    order.DeliveryLongitude,

                PaymentMethod =
                    order.PaymentMethod,

                CustomerNote =
                    order.CustomerNote,

                // MySQL datetime(6) saat dilimi türünü tutmaz.
                // İçerik UTC olarak saklandığından okurken Kind
                // bilgisini geri ekleyerek JSON'da Z üretiriz.
                RequestedDeliveryAtUtc =
                    order.RequestedDeliveryAtUtc.HasValue
                        ? DateTime.SpecifyKind(
                            order.RequestedDeliveryAtUtc.Value,
                            DateTimeKind.Utc)
                        : null,

                TotalPrice =
                    order.TotalPrice,

                Status =
                    order.Status,

                CreatedAt =
                    order.CreatedAt,

                StatusUpdatedAt =
                    order.StatusUpdatedAt,

                Items =
                    order.OrderItems
                        .Select(
                            item =>
                                new OrderItemResponse
                                {
                                    OrderItemId =
                                        item.Id,

                                    FoodId =
                                        item.FoodId,

                                    FoodName =
                                        item.FoodName,

                                    Quantity =
                                        item.Quantity,

                                    UnitType =
                                        item.UnitTypeSnapshot,

                                    UnitPrice =
                                        item.UnitPrice,

                                    TotalPrice =
                                        item.TotalPrice
                                })
                        .ToList()
            };
        }
    }
}
