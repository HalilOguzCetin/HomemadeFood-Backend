namespace HomemadeFood.Api.DTOs.Admin
{
    public class AdminOrderItemResponse
    {
        public int OrderItemId { get; set; }

        public int FoodId { get; set; }

        public string FoodName { get; set; } =
            string.Empty;

        public int Quantity { get; set; }

        public string UnitTypeSnapshot { get; set; } = string.Empty;

        public decimal UnitPrice { get; set; }

        public decimal TotalPrice { get; set; }
    }
}
