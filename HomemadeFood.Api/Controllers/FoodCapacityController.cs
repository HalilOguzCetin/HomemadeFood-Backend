using HomemadeFood.Api.Constants;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.DTOs.Common;
using HomemadeFood.Api.DTOs.Food;
using HomemadeFood.Api.Interfaces;
using HomemadeFood.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Controllers
{
    [ApiController]
    [Route("api/Food")]
    public sealed class FoodCapacityController : ControllerBase
    {
        private readonly AppDbContext _dbContext;
        private readonly IAppClock _appClock;

        public FoodCapacityController(
            AppDbContext dbContext,
            IAppClock appClock)
        {
            _dbContext = dbContext;
            _appClock = appClock;
        }

        // GET /api/Food/20/capacity?date=2026-12-13
        // date atlanirsa bugunun Turkiye tarihi kullanilir.
        [AllowAnonymous]
        [HttpGet("{foodId:int}/capacity")]
        public async Task<IActionResult> GetDailyCapacity(
            int foodId,
            [FromQuery] DateOnly? date = null,
            CancellationToken cancellationToken = default)
        {
            if (foodId <= 0)
            {
                return BadRequest(
                    ApiResponse<object>.Fail(
                        ApiResponseCodes.BadRequest,
                        "Yemek ID pozitif olmalıdır."));
            }

            var turkeyDate = date ?? _appClock.TurkeyToday;

            // Gunun sonunu hesaplamak icin bir sonraki gun gerekli.
            if (turkeyDate == DateOnly.MaxValue)
            {
                return BadRequest(
                    ApiResponse<object>.Fail(
                        ApiResponseCodes.BadRequest,
                        "Belirtilen tarih desteklenmiyor."));
            }

            var food = await _dbContext.Foods
                .AsNoTracking()
                .Where(x => x.Id == foodId)
                .Select(x => new
                {
                    x.Id,
                    x.UnitType,
                    x.DailyCapacity
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (food == null)
            {
                return NotFound(
                    ApiResponse<object>.Fail(
                        ApiResponseCodes.FoodNotFound,
                        "Yemek bulunamadı."));
            }

            var reservedQuantity =
                await FoodCapacityQuery.GetReservedQuantityAsync(
                    _dbContext,
                    foodId,
                    turkeyDate,
                    cancellationToken);

            var result = new FoodDailyCapacityResponse
            {
                FoodId = food.Id,
                Date = turkeyDate,
                UnitType = food.UnitType,
                DailyCapacity = food.DailyCapacity,
                ReservedQuantity = reservedQuantity,
                RemainingCapacity = Math.Max(
                    0,
                    food.DailyCapacity - reservedQuantity)
            };

            return Ok(
                ApiResponse<FoodDailyCapacityResponse>.Succeed(
                    result,
                    "Yemeğin günlük kapasitesi getirildi."));
        }
    }
}
