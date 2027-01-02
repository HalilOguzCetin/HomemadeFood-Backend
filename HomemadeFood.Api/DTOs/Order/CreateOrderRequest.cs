using System.ComponentModel.DataAnnotations;
using HomemadeFood.Api.Constants;

namespace HomemadeFood.Api.DTOs.Order
{
    public class CreateOrderRequest
    {
        [Range(
            1,
            int.MaxValue,
            ErrorMessage = "Geçerli bir teslimat adresi seçilmelidir.")]
        public int AddressId { get; set; }

        [Required(ErrorMessage = "Ödeme yöntemi zorunludur.")]
        [RegularExpression(
    PaymentMethods.ValidationPattern,
    ErrorMessage =
        "Şu anda yalnızca kapıda nakit ödeme kullanılabilir. Online ödeme henüz etkin değil.")]
        public string PaymentMethod { get; set; }
    = PaymentMethods.CashOnDelivery;

        [MaxLength(
            500,
            ErrorMessage = "Sipariş notu en fazla 500 karakter olabilir.")]
        public string CustomerNote { get; set; }
            = string.Empty;

        // Planlı teslimat seçildiyse UTC ISO-8601 tarih verilir.
        // Örnek: 2026-12-15T15:00:00Z
        // null = anlık sipariş; minimum ön süre isteyen yemeklerde
        // sipariş servisi tarafından reddedilir.
        public DateTime? RequestedDeliveryAtUtc { get; set; }
    }
}