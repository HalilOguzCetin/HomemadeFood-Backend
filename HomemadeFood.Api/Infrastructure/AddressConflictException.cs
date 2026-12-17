namespace HomemadeFood.Api.Infrastructure;
public sealed class AddressConflictException : Exception
{
    public AddressConflictException() : base("Adres başka bir işlemle değişti. Listeyi yenileyerek tekrar deneyin.") { }
}
