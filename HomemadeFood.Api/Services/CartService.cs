using HomemadeFood.Api.Constants;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.DTOs.Cart;
using HomemadeFood.Api.Interfaces;
using Microsoft.EntityFrameworkCore;
using CartEntity = HomemadeFood.Api.Entities.Cart;
using CartItemEntity = HomemadeFood.Api.Entities.CartItem;

namespace HomemadeFood.Api.Services
{
    public class CartService : ICartService
    {
        private readonly ICartRepository _cartRepository;
        private readonly IFoodRepository _foodRepository;
        private readonly AppDbContext _dbContext;
        private readonly IProducerAvailabilityService
            _producerAvailabilityService;

        public CartService(
            ICartRepository cartRepository,
            IFoodRepository foodRepository,
            AppDbContext dbContext,
            IProducerAvailabilityService
                producerAvailabilityService)
        {
            _cartRepository = cartRepository;
            _foodRepository = foodRepository;
            _dbContext = dbContext;
            _producerAvailabilityService =
                producerAvailabilityService;
        }

        public async Task<CartResponse> GetCartAsync(
            int userId)
        {
            var cart =
                await _cartRepository
                    .GetByUserIdWithDetailsAsync(userId);

            var response =
                MapToResponse(cart);

            /*
             * IsCurrentlyOpen çalışma saatleri + manuel
             * AvailabilityMode üzerinden dinamik hesaplanır.
             *
             * CartResponse içinde bu alan set edilmezse bool
             * varsayılan olarak false döner ve açık işletme
             * Android tarafında yanlışlıkla kapalı görünebilir.
             */
            if (cart != null)
            {
                response.IsCurrentlyOpen =
                    await _producerAvailabilityService
                        .IsProducerCurrentlyOpenAsync(
                            cart.ProducerProfileId);
            }

            return response;
        }

        public async Task<CartResponse?> AddItemAsync(
            int userId,
            AddCartItemRequest request)
        {
            var food =
                await _foodRepository
                    .GetAvailableFoodByIdAsync(
                        request.FoodId);

            // Bulunmayan veya satışta olmayan yemek
            // sepete eklenemez.
            if (food == null)
            {
                return null;
            }

            /*
             * İşletmenin platform uygunluğu,
             * haftalık çalışma programı ve manuel
             * açık/kapalı override bilgisi birlikte
             * değerlendirilir.
             *
             * Kapalı işletmeden yeni ürün sepete
             * eklenemez.
             */
            var isProducerCurrentlyOpen =
                await _producerAvailabilityService
                    .IsProducerCurrentlyOpenAsync(
                        food.ProducerProfileId);

            if (!isProducerCurrentlyOpen)
            {
                return null;
            }

            // Ürün öneri ekranından geliyorsa;
            // aramanın müşteriye ait olduğu,
            // yemeğin gerçekten seçildiği ve
            // üreticinin eşleştiği kontrol edilir.
            if (request.RecommendationSearchId.HasValue)
            {
                var isValidRecommendation =
                    await IsValidRecommendationAsync(
                        userId,
                        food.Id,
                        food.ProducerProfileId,
                        request.RecommendationSearchId.Value);

                if (!isValidRecommendation)
                {
                    return null;
                }
            }

            var cart =
                await _cartRepository
                    .GetTrackedByUserIdWithItemsAsync(
                        userId);

            if (cart == null)
            {
                cart = new CartEntity
                {
                    UserId = userId,

                    ProducerProfileId =
                        food.ProducerProfileId,

                    RecommendationSearchId =
                        request.RecommendationSearchId,

                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                cart.Items.Add(
                    new CartItemEntity
                    {
                        FoodId = food.Id,
                        UnitTypeSnapshot = food.UnitType,
                        Quantity = request.Quantity,
                        CreatedAt = DateTime.UtcNow
                    });

                await _cartRepository.AddAsync(cart);
            }
            else
            {
                // Mevcut sepette yalnızca aynı üreticinin
                // yemekleri bulunabilir.
                if (cart.ProducerProfileId !=
                    food.ProducerProfileId)
                {
                    return null;
                }

                if (request.RecommendationSearchId.HasValue)
                {
                    // Sepet daha önce başka bir öneri
                    // aramasına bağlandıysa yeni ve farklı
                    // bir öneri bağlantısı kabul edilmez.
                    if (cart.RecommendationSearchId.HasValue &&
                        cart.RecommendationSearchId.Value !=
                        request.RecommendationSearchId.Value)
                    {
                        return null;
                    }

                    cart.RecommendationSearchId =
                        request.RecommendationSearchId;
                }

                var existingItem =
                    cart.Items.FirstOrDefault(
                        x => x.FoodId == food.Id);

                if (existingItem != null)
                {
                    // Sepete eklendikten sonra üretici satış birimini
                    // değiştirdiyse eski snapshot sessizce yeni birime
                    // çevrilmez. Ürün yeniden sepete eklenmelidir.
                    if (!string.Equals(
                            existingItem.UnitTypeSnapshot,
                            food.UnitType,
                            StringComparison.Ordinal))
                    {
                        return null;
                    }

                    var newQuantity =
                        existingItem.Quantity +
                        request.Quantity;

                    if (newQuantity > 50)
                    {
                        return null;
                    }

                    existingItem.Quantity =
                        newQuantity;
                }
                else
                {
                    cart.Items.Add(
                        new CartItemEntity
                        {
                            FoodId = food.Id,
                            UnitTypeSnapshot = food.UnitType,
                            Quantity = request.Quantity,
                            CreatedAt = DateTime.UtcNow
                        });
                }

                cart.UpdatedAt = DateTime.UtcNow;
            }

            await _cartRepository.SaveChangesAsync();

            return await GetCartAsync(userId);
        }

        public async Task<CartResponse?> UpdateItemAsync(
            int userId,
            int cartItemId,
            UpdateCartItemRequest request)
        {
            var cart =
                await _cartRepository
                    .GetTrackedByUserIdWithItemsAsync(
                        userId);

            if (cart == null)
            {
                return null;
            }

            var cartItem =
                cart.Items.FirstOrDefault(
                    x => x.Id == cartItemId);

            if (cartItem == null)
            {
                return null;
            }

            /*
             * İşletme kapandıktan sonra müşteri
             * sepetindeki miktarı azaltabilir.
             * Fakat miktar artırmak yeni sipariş
             * talebi olduğu için işletme açık olmalıdır.
             */
            if (
                request.Quantity >
                    cartItem.Quantity
            )
            {
                var currentFood =
                    await _foodRepository
                        .GetAvailableFoodByIdAsync(
                            cartItem.FoodId);

                if (currentFood == null ||
                    !string.Equals(
                        cartItem.UnitTypeSnapshot,
                        currentFood.UnitType,
                        StringComparison.Ordinal))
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
            }

            cartItem.Quantity = request.Quantity;
            cart.UpdatedAt = DateTime.UtcNow;

            await _cartRepository.SaveChangesAsync();

            return await GetCartAsync(userId);
        }

        public async Task<CartResponse?> RemoveItemAsync(
            int userId,
            int cartItemId)
        {
            var cart =
                await _cartRepository
                    .GetTrackedByUserIdWithItemsAsync(
                        userId);

            if (cart == null)
            {
                return null;
            }

            var cartItem =
                cart.Items.FirstOrDefault(
                    x => x.Id == cartItemId);

            if (cartItem == null)
            {
                return null;
            }

            // Sepette yalnızca bu ürün kaldıysa,
            // boş sepet bırakmak yerine sepeti sil.
            if (cart.Items.Count == 1)
            {
                _cartRepository.Remove(cart);
            }
            else
            {
                _cartRepository.RemoveItem(cartItem);
                cart.UpdatedAt = DateTime.UtcNow;
            }

            await _cartRepository.SaveChangesAsync();

            return await GetCartAsync(userId);
        }

        public async Task<bool> ClearCartAsync(
            int userId)
        {
            var cart =
                await _cartRepository
                    .GetTrackedByUserIdWithItemsAsync(
                        userId);

            if (cart == null)
            {
                return false;
            }

            _cartRepository.Remove(cart);

            await _cartRepository.SaveChangesAsync();

            return true;
        }

        private async Task<bool>
            IsValidRecommendationAsync(
                int customerUserId,
                int foodId,
                int producerProfileId,
                int recommendationSearchId)
        {
            return await _dbContext
                .RecommendationSearches
                .AsNoTracking()
                .AnyAsync(
                    x =>
                        x.Id == recommendationSearchId &&

                        x.CustomerUserId ==
                        customerUserId &&

                        x.SelectedFoodId ==
                        foodId &&

                        x.SelectedProducerProfileId ==
                        producerProfileId &&

                        x.SelectedAtUtc.HasValue);
        }

        private static CartResponse MapToResponse(
            CartEntity? cart)
        {
            if (cart == null)
            {
                return new CartResponse
                {
                    CartId = null,

                    ProducerProfileId = null,

                    RecommendationSearchId = null,

                    BusinessName = string.Empty,

                    Items =
                        new List<CartItemResponse>(),

                    TotalQuantity = 0,

                    TotalPrice = 0
                };
            }

            var items =
                cart.Items
                    .OrderByDescending(
                        x => x.CreatedAt)
                    .Select(
                        x =>
                        {
                            var isUnitTypeCurrent =
                                string.Equals(
                                    x.UnitTypeSnapshot,
                                    x.Food.UnitType,
                                    StringComparison.Ordinal);

                            var isAvailable =
                                x.Food.IsAvailable &&

                                x.Food.Category.IsActive &&

                                cart.ProducerProfile
                                    .IsApproved &&

                                cart.ProducerProfile
                                    .IsAvailable &&

                                cart.ProducerProfile
                                    .VerificationStatus ==
                                ProducerVerificationStatuses
                                    .Approved;

                            return new CartItemResponse
                            {
                                CartItemId = x.Id,
                                FoodId = x.FoodId,
                                FoodName = x.Food.Name,
                                ImageUrl = x.Food.ImageUrl,
                                UnitPrice = x.Food.Price,
                                UnitType =
                                    x.UnitTypeSnapshot,
                                IsUnitTypeCurrent =
                                    isUnitTypeCurrent,
                                MinimumOrderLeadTimeMinutes =
                                    x.Food.MinimumOrderLeadTimeMinutes,
                                Quantity = x.Quantity,

                                LineTotal =
                                    x.Food.Price *
                                    x.Quantity,

                                IsAvailable =
                                    isAvailable
                            };
                        })
                    .ToList();

            return new CartResponse
            {
                CartId = cart.Id,

                ProducerProfileId =
                    cart.ProducerProfileId,

                RecommendationSearchId =
                    cart.RecommendationSearchId,

                BusinessName =
                    cart.ProducerProfile.BusinessName,

                Items = items,

                TotalQuantity =
                    items.Sum(x => x.Quantity),

                TotalPrice =
                    items.Sum(x => x.LineTotal)
            };
        }
    }
}