namespace AiTravelAssistant.Domain;

public sealed class Supplier
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ICollection<SupplierOffer> Offers { get; set; } = [];
}

public sealed class TravelService
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ServiceType Type { get; set; }
    public string Destination { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int? HotelCategory { get; set; }
    public string? MealPlan { get; set; }
    public ICollection<SupplierOffer> Offers { get; set; } = [];
}

public sealed class SupplierOffer
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;
    public int TravelServiceId { get; set; }
    public TravelService TravelService { get; set; } = null!;
    public decimal UnitPrice { get; set; }
    public string Currency { get; set; } = "RUB";
    public PricingUnit PricingUnit { get; set; }
    public int AvailableQuantity { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly ValidTo { get; set; }
    public string SourceReference { get; set; } = string.Empty;
    public DateOnly? LastUpdatedAt { get; set; }
    public bool AvailabilityConfirmed { get; set; }
}

public sealed class MarketPriceObservation
{
    public int Id { get; set; }
    public string Destination { get; set; } = string.Empty;
    public int HotelCategory { get; set; }
    public string MealPlan { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Currency { get; set; } = "RUB";
    public DateOnly ObservedAt { get; set; }
    public string Source { get; set; } = string.Empty;
}

public sealed class ClientTravelRequest
{
    public int Id { get; set; }
    public string OriginalText { get; set; } = string.Empty;
    public string? Destination { get; set; }
    public int? Travelers { get; set; }
    public int? Nights { get; set; }
    public DateOnly? DepartureFrom { get; set; }
    public DateOnly? DepartureTo { get; set; }
    public decimal? MaxBudgetRub { get; set; }
    public int? HotelCategory { get; set; }
    public string? MealPlan { get; set; }
    public string MissingFieldsJson { get; set; } = "[]";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public enum ServiceType
{
    Hotel,
    Flight,
    Transfer,
    Excursion
}

public enum PricingUnit
{
    PerNight,
    PerPerson,
    PerBooking
}
