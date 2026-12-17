using AiTravelAssistant.Application;
using AiTravelAssistant.Domain;
using Microsoft.EntityFrameworkCore;

namespace AiTravelAssistant.Infrastructure.Persistence;

public sealed class TravelDataStore(AiTravelAssistantDbContext db) : ITravelDataStore
{
    public async Task<IReadOnlyList<TravelOfferDto>> GetOffersAsync(
        string destination,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        var offers = await db.SupplierOffers
            .Include(x => x.Supplier)
            .Include(x => x.TravelService)
            .Where(x => x.TravelService.Destination == destination
                        && x.ValidFrom <= to
                        && x.ValidTo >= from
                        && x.AvailableQuantity > 0
                        && x.AvailabilityConfirmed)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return offers.Select(x => new TravelOfferDto(
            x.Id,
            x.Supplier.Name,
            x.TravelService.Name,
            x.TravelService.Type.ToString(),
            x.TravelService.Destination,
            x.UnitPrice,
            x.Currency,
            x.PricingUnit.ToString(),
            x.TravelService.HotelCategory,
            x.TravelService.MealPlan,
            x.AvailableQuantity,
            x.AvailabilityConfirmed,
            x.ValidFrom,
            x.ValidTo,
            x.SourceReference,
            x.LastUpdatedAt)).ToList();
    }

    public async Task<IReadOnlyList<MarketPriceDto>> GetMarketPricesAsync(
        string destination,
        int hotelCategory,
        string mealPlan,
        CancellationToken cancellationToken = default)
    {
        var observations = await db.MarketPriceObservations
            .Where(x => x.Destination == destination
                        && x.HotelCategory == hotelCategory
                        && x.MealPlan == mealPlan)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return observations.Select(x =>
            new MarketPriceDto(x.Price, x.Currency, x.ObservedAt, x.Source)).ToList();
    }
}
