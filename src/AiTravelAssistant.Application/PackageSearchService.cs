namespace AiTravelAssistant.Application;

public sealed class PackageSearchService(ITravelDataStore dataStore)
{
    public async Task<IReadOnlyList<PackageReport>> SearchAsync(
        TravelRequirements requirements,
        CancellationToken cancellationToken = default)
    {
        // Do not turn incomplete requirements into a search that appears valid.
        if (requirements.Destination is null || requirements.Travelers is null || requirements.Nights is null
            || requirements.DepartureFrom is null || requirements.DepartureTo is null
            || requirements.HotelCategory is null || requirements.MealPlan is null)
            return [];

        var offers = await dataStore.GetOffersAsync(
            requirements.Destination,
            requirements.DepartureFrom.Value,
            requirements.DepartureTo.Value,
            cancellationToken);

        var hotels = offers
            .Where(x => x.ServiceType == "Hotel"
                        && x.Currency == "RUB"
                        && x.HotelCategory == requirements.HotelCategory.Value
                        && string.Equals(x.MealPlan, requirements.MealPlan, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var flights = offers.Where(x => x.ServiceType == "Flight" && x.Currency == "RUB").ToList();
        var transfers = offers.Where(x => x.ServiceType == "Transfer" && x.Currency == "RUB").ToList();

        var market = await dataStore.GetMarketPricesAsync(
            requirements.Destination,
            requirements.HotelCategory.Value,
            requirements.MealPlan,
            cancellationToken);

        var marketValues = market.Where(x => x.Currency == "RUB").Select(x => x.Price).OrderBy(x => x).ToList();
        var marketMin = marketValues.FirstOrDefault();
        var marketMedian = marketValues.Count == 0 ? 0 : marketValues[marketValues.Count / 2];
        var marketMax = marketValues.LastOrDefault();

        var reports = new List<PackageReport>();
        foreach (var hotel in hotels)
        {
            var flight = flights.FirstOrDefault();
            var transfer = transfers.FirstOrDefault();
            if (flight is null)
                continue;

            var hotelCost = hotel.UnitPrice * requirements.Nights.Value;
            var flightCost = flight.UnitPrice * requirements.Travelers.Value;
            var transferCost = transfer?.UnitPrice ?? 0m;
            var cost = hotelCost + flightCost + transferCost;
            var salePrice = Math.Round(cost * 1.18m, 0, MidpointRounding.AwayFromZero);
            var profit = salePrice - cost;
            var margin = salePrice == 0 ? 0 : profit / salePrice * 100m;

            var marketDifference = marketMedian == 0 ? 0 : (salePrice - marketMedian) / marketMedian * 100m;
            var budgetPenalty = requirements.MaxBudgetRub is > 0
                ? Math.Max(0, salePrice - requirements.MaxBudgetRub.Value) / requirements.MaxBudgetRub.Value * 100m
                : 0;
            var score = 100m
                         - budgetPenalty * 2m
                         - Math.Abs(marketDifference) * 0.25m
                         + margin * 0.35m;

            var explanations = new List<string>
            {
                $"Себестоимость подтверждена по офферам поставщиков; рыночная цена не используется как закупочная.",
                requirements.MaxBudgetRub is null
                    ? "Бюджет клиента не указан; соответствие бюджету не оценивалось."
                    : salePrice <= requirements.MaxBudgetRub.Value
                    ? "Цена предложения укладывается в указанный бюджет."
                    : "Цена предложения превышает указанный бюджет.",
                marketMedian == 0
                    ? "Для сопоставимых рыночных наблюдений недостаточно данных."
                    : $"Цена отличается от медианы рынка на {marketDifference:+0.0;-0.0;0.0}%."
            };

            var components = new List<string>
            {
                $"Отель: {hotel.ServiceName}",
                $"Перелёт: {flight.ServiceName}",
                transfer is null ? "Трансфер не включён" : $"Трансфер: {transfer.ServiceName}"
            };

            reports.Add(new PackageReport(
                $"{hotel.ServiceName} + {flight.ServiceName}",
                cost,
                salePrice,
                profit,
                margin,
                marketValues.Count == 0 ? null : marketMin,
                marketValues.Count == 0 ? null : marketMedian,
                marketValues.Count == 0 ? null : marketMax,
                marketDifference,
                score,
                components,
                explanations));
        }

        return reports.OrderByDescending(x => x.Score).ToList();
    }
}
