using AiTravelAssistant.Domain;
using Microsoft.EntityFrameworkCore;

namespace AiTravelAssistant.Infrastructure.Persistence;

public static class SeedData
{
    public static async Task InitializeAsync(AiTravelAssistantDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        if (await db.SupplierOffers.AnyAsync())
            return;

        var suppliers = new[]
        {
            new Supplier { Name = "Demo Туроператор Север" },
            new Supplier { Name = "Demo Авиа" },
            new Supplier { Name = "Demo Трансферы" }
        };
        db.Suppliers.AddRange(suppliers);

        var services = new[]
        {
            new TravelService { Name = "Sea Pearl 4*", Type = ServiceType.Hotel, Destination = "Turkey", Description = "Demo hotel offer", HotelCategory = 4, MealPlan = "AI" },
            new TravelService { Name = "Lemon Garden 4*", Type = ServiceType.Hotel, Destination = "Turkey", Description = "Demo hotel offer", HotelCategory = 4, MealPlan = "AI" },
            new TravelService { Name = "Azure Coast 4*", Type = ServiceType.Hotel, Destination = "Turkey", Description = "Demo hotel offer", HotelCategory = 4, MealPlan = "AI" },
            new TravelService { Name = "Demo перелёт Москва–Анталья", Type = ServiceType.Flight, Destination = "Turkey", Description = "Demo flight offer" },
            new TravelService { Name = "Demo трансфер аэропорт–отель", Type = ServiceType.Transfer, Destination = "Turkey", Description = "Demo transfer offer" }
        };
        db.TravelServices.AddRange(services);
        await db.SaveChangesAsync();

        var validFrom = new DateOnly(2027, 7, 1);
        var validTo = new DateOnly(2027, 7, 31);
        var priceUpdatedAt = new DateOnly(2026, 12, 10);
        db.SupplierOffers.AddRange(
            new SupplierOffer { Supplier = suppliers[0], TravelService = services[0], UnitPrice = 12_500m, Currency = "RUB", PricingUnit = PricingUnit.PerNight, AvailableQuantity = 5, ValidFrom = validFrom, ValidTo = validTo, LastUpdatedAt = priceUpdatedAt, SourceReference = "Demo supplier contract/2027-07" },
            new SupplierOffer { Supplier = suppliers[0], TravelService = services[1], UnitPrice = 11_800m, Currency = "RUB", PricingUnit = PricingUnit.PerNight, AvailableQuantity = 4, ValidFrom = validFrom, ValidTo = validTo, LastUpdatedAt = priceUpdatedAt, SourceReference = "Demo supplier price list/2027-07" },
            new SupplierOffer { Supplier = suppliers[0], TravelService = services[2], UnitPrice = 14_100m, Currency = "RUB", PricingUnit = PricingUnit.PerNight, AvailableQuantity = 3, ValidFrom = validFrom, ValidTo = validTo, LastUpdatedAt = priceUpdatedAt, SourceReference = "Demo supplier confirmation/2027-07" },
            new SupplierOffer { Supplier = suppliers[1], TravelService = services[3], UnitPrice = 18_000m, Currency = "RUB", PricingUnit = PricingUnit.PerPerson, AvailableQuantity = 20, ValidFrom = validFrom, ValidTo = validTo, LastUpdatedAt = priceUpdatedAt, SourceReference = "Demo aviation fare sheet/2027-07" },
            new SupplierOffer { Supplier = suppliers[2], TravelService = services[4], UnitPrice = 7_500m, Currency = "RUB", PricingUnit = PricingUnit.PerBooking, AvailableQuantity = 10, ValidFrom = validFrom, ValidTo = validTo, LastUpdatedAt = priceUpdatedAt, SourceReference = "Demo transfer tariff/2027-07" });

        db.MarketPriceObservations.AddRange(
            new MarketPriceObservation { Destination = "Turkey", HotelCategory = 4, MealPlan = "AI", Price = 225_000m, Currency = "RUB", ObservedAt = new DateOnly(2026, 12, 1), Source = "Demo authorised market feed" },
            new MarketPriceObservation { Destination = "Turkey", HotelCategory = 4, MealPlan = "AI", Price = 240_000m, Currency = "RUB", ObservedAt = new DateOnly(2026, 12, 5), Source = "Demo authorised market feed" },
            new MarketPriceObservation { Destination = "Turkey", HotelCategory = 4, MealPlan = "AI", Price = 258_000m, Currency = "RUB", ObservedAt = new DateOnly(2026, 12, 10), Source = "Demo authorised market feed" });

        await db.SaveChangesAsync();
    }
}
