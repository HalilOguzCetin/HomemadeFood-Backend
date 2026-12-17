using System.ComponentModel.DataAnnotations;

namespace HomemadeFood.Api.DTOs.Address
{
    public class CreateAddressRequest
    {
        [Required(ErrorMessage = "Adres başlığı zorunludur.")]
        [MaxLength(50, ErrorMessage = "Adres başlığı en fazla 50 karakter olabilir.")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Açık adres zorunludur.")]
        [MaxLength(500, ErrorMessage = "Açık adres en fazla 500 karakter olabilir.")]
        public string FullAddress { get; set; } = string.Empty;

        [Range(
            typeof(double),
            "-90",
            "90",
            ErrorMessage = "Enlem -90 ile 90 arasında olmalıdır.",
            ParseLimitsInInvariantCulture = true,
            ConvertValueInInvariantCulture = true)]
        public double Latitude { get; set; }

        [Range(
            typeof(double),
            "-180",
            "180",
            ErrorMessage = "Boylam -180 ile 180 arasında olmalıdır.",
            ParseLimitsInInvariantCulture = true,
            ConvertValueInInvariantCulture = true)]
        public double Longitude { get; set; }

        public bool IsDefault { get; set; }
        [Required(ErrorMessage = "İl bilgisi zorunludur."), MaxLength(100)]
        public string City { get; set; } = string.Empty;
        [Required(ErrorMessage = "İlçe bilgisi zorunludur."), MaxLength(100)]
        public string District { get; set; } = string.Empty;
        [Required(ErrorMessage = "Mahalle bilgisi zorunludur."), MaxLength(120)]
        public string Neighborhood { get; set; } = string.Empty;
        [Required(ErrorMessage = "Cadde veya sokak bilgisi zorunludur."), MaxLength(150)]
        public string Street { get; set; } = string.Empty;
        [Required(ErrorMessage = "Bina numarası bilgisi zorunludur."), MaxLength(30)]
        public string BuildingNo { get; set; } = string.Empty;

        [MaxLength(20)]
        public string? Floor { get; set; }
        [MaxLength(20)]
        public string? ApartmentNo { get; set; }
        [MaxLength(300)]
        public string? AddressNote { get; set; }
    }
}
