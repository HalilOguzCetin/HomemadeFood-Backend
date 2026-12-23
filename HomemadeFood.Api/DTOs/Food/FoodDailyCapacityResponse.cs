namespace HomemadeFood.Api.DTOs.Food
{
    public sealed class FoodDailyCapacityResponse
    {
        public int FoodId { get; set; }

        // Turkey time zone, YYYY-MM-DD olarak JSON'a yazilir.
        public DateOnly Date { get; set; }

        public string UnitType { get; set; } = string.Empty;

        public int DailyCapacity { get; set; }

        public int ReservedQuantity { get; set; }

        public int RemainingCapacity { get; set; }
    }
}
