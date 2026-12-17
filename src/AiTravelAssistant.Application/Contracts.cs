namespace AiTravelAssistant.Application;

public sealed record TravelRequirements(
    string? Destination,
    int? Travelers,
    int? Nights,
    DateOnly? DepartureFrom,
    DateOnly? DepartureTo,
    decimal? MaxBudgetRub,
    int? HotelCategory,
    string? MealPlan,
    IReadOnlyList<string> MissingFields);

public sealed record TravelOfferDto(
    int Id,
    string Supplier,
    string ServiceName,
    string ServiceType,
    string Destination,
    decimal UnitPrice,
    string Currency,
    string PricingUnit,
    int? HotelCategory,
    string? MealPlan,
    int AvailableQuantity,
    bool AvailabilityConfirmed,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    string SourceReference,
    DateOnly? LastUpdatedAt);

public sealed record MarketPriceDto(
    decimal Price,
    string Currency,
    DateOnly ObservedAt,
    string Source);

public sealed record PackageReport(
    string Name,
    decimal Cost,
    decimal SalePrice,
    decimal Profit,
    decimal MarginPercent,
    decimal? MarketMin,
    decimal? MarketMedian,
    decimal? MarketMax,
    decimal PriceVsMarketPercent,
    decimal Score,
    IReadOnlyList<string> Components,
    IReadOnlyList<string> Explanation);
