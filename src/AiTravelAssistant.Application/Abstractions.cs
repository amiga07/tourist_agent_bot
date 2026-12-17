namespace AiTravelAssistant.Application;

public interface IRequestInterpreter
{
    TravelRequirements Interpret(string text);
}

public interface ITravelDataStore
{
    Task<IReadOnlyList<TravelOfferDto>> GetOffersAsync(
        string destination,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MarketPriceDto>> GetMarketPricesAsync(
        string destination,
        int hotelCategory,
        string mealPlan,
        CancellationToken cancellationToken = default);
}
