using AiTravelAssistant.Application;
using AiTravelAssistant.Domain;
using AiTravelAssistant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddDbContext<AiTravelAssistantDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default")
                      ?? "Data Source=ai-travel-assistant.db"));

builder.Services.AddSingleton<IRequestInterpreter, RuleBasedRequestInterpreter>();
builder.Services.AddScoped<ITravelDataStore, TravelDataStore>();
builder.Services.AddScoped<PackageSearchService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AiTravelAssistantDbContext>();
    await db.Database.EnsureCreatedAsync();
    await EnsureSqliteColumnAsync(db, "TravelServices", "Description", "TEXT NOT NULL DEFAULT ''");
    await EnsureSqliteColumnAsync(db, "SupplierOffers", "LastUpdatedAt", "TEXT NULL");
    await EnsureSqliteColumnAsync(db, "SupplierOffers", "AvailabilityConfirmed", "INTEGER NOT NULL DEFAULT 0");
    await SeedData.InitializeAsync(db);
    await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS ClientTravelRequests (
            Id INTEGER NOT NULL CONSTRAINT PK_ClientTravelRequests PRIMARY KEY AUTOINCREMENT,
            OriginalText TEXT NOT NULL,
            Destination TEXT NULL,
            Travelers INTEGER NULL,
            Nights INTEGER NULL,
            DepartureFrom TEXT NULL,
            DepartureTo TEXT NULL,
            MaxBudgetRub TEXT NULL,
            HotelCategory INTEGER NULL,
            MealPlan TEXT NULL,
            MissingFieldsJson TEXT NOT NULL,
            CreatedAtUtc TEXT NOT NULL,
            UpdatedAtUtc TEXT NOT NULL
        );
        """);
}

app.MapGet("/api/catalog", async (AiTravelAssistantDbContext db, CancellationToken cancellationToken) =>
{
    var offers = await db.SupplierOffers.AsNoTracking()
        .Include(x => x.Supplier)
        .Include(x => x.TravelService)
        .OrderBy(x => x.TravelService.Destination)
        .ThenBy(x => x.TravelService.Name)
        .Select(x => new CatalogOfferResponse(
            x.Id,
            x.TravelServiceId,
            x.SupplierId,
            x.TravelService.Name,
            x.TravelService.Type.ToString(),
            x.TravelService.Destination,
            x.TravelService.Description,
            x.TravelService.HotelCategory,
            x.TravelService.MealPlan,
            x.Supplier.Name,
            x.UnitPrice,
            x.Currency,
            x.PricingUnit.ToString(),
            x.AvailableQuantity,
            x.AvailabilityConfirmed,
            x.ValidFrom,
            x.ValidTo,
            x.LastUpdatedAt,
            x.SourceReference))
        .ToListAsync(cancellationToken);
    return Results.Ok(offers);
});

app.MapGet("/api/catalog/{id:int}", async (
    int id,
    AiTravelAssistantDbContext db,
    CancellationToken cancellationToken) =>
{
    var offer = await GetCatalogOfferAsync(db, id, cancellationToken);
    return offer is null ? Results.NotFound() : Results.Ok(offer);
});

app.MapGet("/api/suppliers", async (AiTravelAssistantDbContext db, CancellationToken cancellationToken) =>
{
    var suppliers = await db.Suppliers.AsNoTracking()
        .OrderBy(x => x.Name)
        .Select(x => new { x.Id, x.Name, OfferCount = x.Offers.Count })
        .ToListAsync(cancellationToken);
    return Results.Ok(suppliers);
});

app.MapPost("/api/catalog", async (
    SaveCatalogOffer request,
    AiTravelAssistantDbContext db,
    CancellationToken cancellationToken) =>
{
    var error = ValidateCatalogOffer(request);
    if (error is not null) return Results.BadRequest(new { error });
    var (type, pricingUnit) = ParseCatalogEnums(request);
    var supplier = await FindOrCreateSupplierAsync(db, request.SupplierName, cancellationToken);
    var service = new TravelService
    {
        Name = request.ServiceName.Trim(), Type = type, Destination = request.Destination.Trim(),
        Description = request.Description?.Trim() ?? string.Empty,
        HotelCategory = request.HotelCategory, MealPlan = NormalizeMealPlan(request.MealPlan)
    };
    var offer = CreateSupplierOffer(request, supplier, service, pricingUnit);
    db.SupplierOffers.Add(offer);
    await db.SaveChangesAsync(cancellationToken);
    return Results.Created($"/api/catalog/{offer.Id}", await GetCatalogOfferAsync(db, offer.Id, cancellationToken));
});

app.MapPut("/api/catalog/{id:int}", async (
    int id,
    SaveCatalogOffer request,
    AiTravelAssistantDbContext db,
    CancellationToken cancellationToken) =>
{
    var error = ValidateCatalogOffer(request);
    if (error is not null) return Results.BadRequest(new { error });
    var offer = await db.SupplierOffers.Include(x => x.Supplier).Include(x => x.TravelService)
        .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    if (offer is null) return Results.NotFound();
    var (type, pricingUnit) = ParseCatalogEnums(request);
    var supplier = await FindOrCreateSupplierAsync(db, request.SupplierName, cancellationToken);
    offer.Supplier = supplier;
    offer.TravelService.Name = request.ServiceName.Trim();
    offer.TravelService.Type = type;
    offer.TravelService.Destination = request.Destination.Trim();
    offer.TravelService.Description = request.Description?.Trim() ?? string.Empty;
    offer.TravelService.HotelCategory = request.HotelCategory;
    offer.TravelService.MealPlan = NormalizeMealPlan(request.MealPlan);
    ApplySupplierOffer(offer, request, pricingUnit);
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(await GetCatalogOfferAsync(db, offer.Id, cancellationToken));
});

app.MapDelete("/api/catalog/{id:int}", async (
    int id,
    AiTravelAssistantDbContext db,
    CancellationToken cancellationToken) =>
{
    var offer = await db.SupplierOffers.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    if (offer is null) return Results.NotFound();
    db.SupplierOffers.Remove(offer);
    await db.SaveChangesAsync(cancellationToken);
    return Results.NoContent();
});

app.MapPost("/api/requests/analyze", (
    AnalyzeRequest request,
    IRequestInterpreter interpreter) =>
{
    var requirements = interpreter.Interpret(request.Text);
    return Results.Ok(new
    {
        requirements,
        requiresClarification = requirements.MissingFields.Count > 0
    });
});

app.MapPost("/api/requests", async (
    CreateTravelRequest request,
    IRequestInterpreter interpreter,
    AiTravelAssistantDbContext db,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 4000)
        return Results.BadRequest(new { error = "Text is required and must be at most 4000 characters." });

    var requirements = interpreter.Interpret(request.Text);
    var now = DateTime.UtcNow;
    var entity = new ClientTravelRequest
    {
        OriginalText = request.Text.Trim(),
        Destination = requirements.Destination,
        Travelers = requirements.Travelers,
        Nights = requirements.Nights,
        DepartureFrom = requirements.DepartureFrom,
        DepartureTo = requirements.DepartureTo,
        MaxBudgetRub = requirements.MaxBudgetRub,
        HotelCategory = requirements.HotelCategory,
        MealPlan = requirements.MealPlan,
        MissingFieldsJson = JsonSerializer.Serialize(requirements.MissingFields),
        CreatedAtUtc = now,
        UpdatedAtUtc = now
    };
    db.ClientTravelRequests.Add(entity);
    await db.SaveChangesAsync(cancellationToken);
    return Results.Created($"/api/requests/{entity.Id}", ToRequestResponse(entity));
});

app.MapGet("/api/requests", async (AiTravelAssistantDbContext db, CancellationToken cancellationToken) =>
{
    var requests = await db.ClientTravelRequests.AsNoTracking()
        .OrderByDescending(x => x.CreatedAtUtc)
        .Select(x => new ClientTravelRequest
        {
            Id = x.Id, OriginalText = x.OriginalText, Destination = x.Destination,
            Travelers = x.Travelers, Nights = x.Nights, DepartureFrom = x.DepartureFrom,
            DepartureTo = x.DepartureTo, MaxBudgetRub = x.MaxBudgetRub,
            HotelCategory = x.HotelCategory, MealPlan = x.MealPlan,
            MissingFieldsJson = x.MissingFieldsJson, CreatedAtUtc = x.CreatedAtUtc, UpdatedAtUtc = x.UpdatedAtUtc
        }).ToListAsync(cancellationToken);
    return Results.Ok(requests.Select(ToRequestResponse));
});

app.MapGet("/api/requests/{id:int}", async (int id, AiTravelAssistantDbContext db, CancellationToken cancellationToken) =>
{
    var entity = await db.ClientTravelRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    return entity is null ? Results.NotFound() : Results.Ok(ToRequestResponse(entity));
});

app.MapPut("/api/requests/{id:int}/requirements", async (
    int id,
    UpdateTravelRequirements update,
    AiTravelAssistantDbContext db,
    CancellationToken cancellationToken) =>
{
    var entity = await db.ClientTravelRequests.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    if (entity is null) return Results.NotFound();
    if (update.Travelers is <= 0 || update.Nights is <= 0 || update.HotelCategory is < 1 or > 5
        || update.MaxBudgetRub is <= 0 || update.DepartureFrom > update.DepartureTo)
        return Results.BadRequest(new { error = "Requirement values are outside valid ranges." });

    entity.Destination = string.IsNullOrWhiteSpace(update.Destination) ? null : update.Destination.Trim();
    entity.Travelers = update.Travelers;
    entity.Nights = update.Nights;
    entity.DepartureFrom = update.DepartureFrom;
    entity.DepartureTo = update.DepartureTo;
    entity.MaxBudgetRub = update.MaxBudgetRub;
    entity.HotelCategory = update.HotelCategory;
    entity.MealPlan = string.IsNullOrWhiteSpace(update.MealPlan) ? null : update.MealPlan.Trim().ToUpperInvariant();
    entity.MissingFieldsJson = JsonSerializer.Serialize(GetMissingFields(entity));
    entity.UpdatedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(ToRequestResponse(entity));
});

app.MapPost("/api/packages/search", async (
    SearchRequest request,
    IRequestInterpreter interpreter,
    PackageSearchService searchService,
    CancellationToken cancellationToken) =>
{
    var requirements = interpreter.Interpret(request.Text);
    var packages = await searchService.SearchAsync(requirements, cancellationToken);
    return Results.Ok(new
    {
        requirements,
        packages
    });
});

app.Run();

static IReadOnlyList<string> GetMissingFields(ClientTravelRequest request)
{
    var missing = new List<string>();
    if (request.Destination is null) missing.Add("destination");
    if (request.Travelers is null) missing.Add("travelers");
    if (request.Nights is null) missing.Add("nights");
    if (request.DepartureFrom is null || request.DepartureTo is null) missing.Add("departurePeriod");
    if (request.MaxBudgetRub is null) missing.Add("budget");
    if (request.HotelCategory is null) missing.Add("hotelCategory");
    if (request.MealPlan is null) missing.Add("mealPlan");
    return missing;
}

static async Task EnsureSqliteColumnAsync(
    AiTravelAssistantDbContext db,
    string tableName,
    string columnName,
    string definition)
{
    await db.Database.OpenConnectionAsync();
    try
    {
        var connection = db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info(\"{tableName}\")";
        await using var reader = await command.ExecuteReaderAsync();
        var found = false;
        while (await reader.ReadAsync())
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                found = true;
        await reader.DisposeAsync();

        if (!found)
        {
            await using var alter = connection.CreateCommand();
            alter.CommandText = $"ALTER TABLE \"{tableName}\" ADD COLUMN \"{columnName}\" {definition}";
            await alter.ExecuteNonQueryAsync();
        }
    }
    finally
    {
        await db.Database.CloseConnectionAsync();
    }
}

static string? ValidateCatalogOffer(SaveCatalogOffer request)
{
    if (string.IsNullOrWhiteSpace(request.ServiceName) || request.ServiceName.Length > 200)
        return "Service name is required and must be at most 200 characters.";
    if (string.IsNullOrWhiteSpace(request.SupplierName) || request.SupplierName.Length > 200)
        return "Supplier name is required and must be at most 200 characters.";
    if (string.IsNullOrWhiteSpace(request.Destination) || request.Destination.Length > 100)
        return "Destination is required and must be at most 100 characters.";
    if (!Enum.TryParse<ServiceType>(request.Type, true, out var type) || !Enum.IsDefined(type))
        return "Unknown service type.";
    if (!Enum.TryParse<PricingUnit>(request.PricingUnit, true, out var pricingUnit) || !Enum.IsDefined(pricingUnit))
        return "Unknown pricing unit.";
    if (request.UnitPrice <= 0) return "Unit price must be greater than zero.";
    if (request.Currency is null || request.Currency.Length != 3 || !request.Currency.All(char.IsLetter))
        return "Currency must be a three-letter code, such as RUB or EUR.";
    if (request.AvailableQuantity < 0) return "Available quantity cannot be negative.";
    if (request.ValidFrom == default || request.ValidTo == default) return "Offer start and end dates are required.";
    if (request.ValidTo < request.ValidFrom) return "Offer end date must be on or after its start date.";
    if (request.SourceReference is null || string.IsNullOrWhiteSpace(request.SourceReference) || request.SourceReference.Length > 500)
        return "Source reference is required and must be at most 500 characters.";
    if (request.Description?.Length > 2000) return "Description must be at most 2000 characters.";
    if (type == ServiceType.Hotel && request.HotelCategory is < 1 or > 5)
        return "Hotel offers require a category from 1 to 5 stars.";
    if (request.HotelCategory is < 1 or > 5) return "Hotel category must be from 1 to 5 stars.";
    if (request.AvailabilityConfirmed && request.AvailableQuantity == 0)
        return "Confirmed availability requires a positive available quantity.";
    return null;
}

static (ServiceType Type, PricingUnit PricingUnit) ParseCatalogEnums(SaveCatalogOffer request)
    => (Enum.Parse<ServiceType>(request.Type, true), Enum.Parse<PricingUnit>(request.PricingUnit, true));

static string? NormalizeMealPlan(string? mealPlan)
    => string.IsNullOrWhiteSpace(mealPlan) ? null : mealPlan.Trim().ToUpperInvariant();

static async Task<Supplier> FindOrCreateSupplierAsync(
    AiTravelAssistantDbContext db,
    string supplierName,
    CancellationToken cancellationToken)
{
    var normalized = supplierName.Trim();
    var supplier = await db.Suppliers.FirstOrDefaultAsync(
        x => x.Name.ToUpper() == normalized.ToUpper(), cancellationToken);
    if (supplier is not null) return supplier;
    supplier = new Supplier { Name = normalized };
    db.Suppliers.Add(supplier);
    return supplier;
}

static SupplierOffer CreateSupplierOffer(
    SaveCatalogOffer request,
    Supplier supplier,
    TravelService service,
    PricingUnit pricingUnit)
{
    var offer = new SupplierOffer { Supplier = supplier, TravelService = service };
    ApplySupplierOffer(offer, request, pricingUnit);
    return offer;
}

static void ApplySupplierOffer(SupplierOffer offer, SaveCatalogOffer request, PricingUnit pricingUnit)
{
    offer.UnitPrice = request.UnitPrice;
    offer.Currency = request.Currency.Trim().ToUpperInvariant();
    offer.PricingUnit = pricingUnit;
    offer.AvailableQuantity = request.AvailableQuantity;
    offer.AvailabilityConfirmed = request.AvailabilityConfirmed;
    offer.ValidFrom = request.ValidFrom;
    offer.ValidTo = request.ValidTo;
    offer.LastUpdatedAt = request.LastUpdatedAt;
    offer.SourceReference = request.SourceReference.Trim();
}

static async Task<CatalogOfferResponse?> GetCatalogOfferAsync(
    AiTravelAssistantDbContext db,
    int id,
    CancellationToken cancellationToken)
    => await db.SupplierOffers.AsNoTracking()
        .Where(x => x.Id == id)
        .Select(x => new CatalogOfferResponse(
            x.Id, x.TravelServiceId, x.SupplierId, x.TravelService.Name,
            x.TravelService.Type.ToString(), x.TravelService.Destination, x.TravelService.Description,
            x.TravelService.HotelCategory, x.TravelService.MealPlan, x.Supplier.Name,
            x.UnitPrice, x.Currency, x.PricingUnit.ToString(), x.AvailableQuantity,
            x.AvailabilityConfirmed, x.ValidFrom, x.ValidTo, x.LastUpdatedAt, x.SourceReference))
        .FirstOrDefaultAsync(cancellationToken);

static object ToRequestResponse(ClientTravelRequest request) => new
{
    request.Id,
    request.OriginalText,
    requirements = new
    {
        request.Destination, request.Travelers, request.Nights,
        request.DepartureFrom, request.DepartureTo, request.MaxBudgetRub,
        request.HotelCategory, request.MealPlan,
        missingFields = JsonSerializer.Deserialize<string[]>(request.MissingFieldsJson) ?? []
    },
    request.CreatedAtUtc,
    request.UpdatedAtUtc
};

public sealed record AnalyzeRequest(string Text);
public sealed record SearchRequest(string Text);
public sealed record CreateTravelRequest(string Text);
public sealed record UpdateTravelRequirements(
    string? Destination,
    int? Travelers,
    int? Nights,
    DateOnly? DepartureFrom,
    DateOnly? DepartureTo,
    decimal? MaxBudgetRub,
    int? HotelCategory,
    string? MealPlan);
public sealed record SaveCatalogOffer(
    string ServiceName,
    string Type,
    string Destination,
    string? Description,
    int? HotelCategory,
    string? MealPlan,
    string SupplierName,
    decimal UnitPrice,
    string Currency,
    string PricingUnit,
    int AvailableQuantity,
    bool AvailabilityConfirmed,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    DateOnly? LastUpdatedAt,
    string SourceReference);
public sealed record CatalogOfferResponse(
    int Id,
    int TravelServiceId,
    int SupplierId,
    string ServiceName,
    string Type,
    string Destination,
    string Description,
    int? HotelCategory,
    string? MealPlan,
    string SupplierName,
    decimal UnitPrice,
    string Currency,
    string PricingUnit,
    int AvailableQuantity,
    bool AvailabilityConfirmed,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    DateOnly? LastUpdatedAt,
    string SourceReference);
