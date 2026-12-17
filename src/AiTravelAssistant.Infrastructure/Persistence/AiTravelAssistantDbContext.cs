using AiTravelAssistant.Domain;
using Microsoft.EntityFrameworkCore;

namespace AiTravelAssistant.Infrastructure.Persistence;

public sealed class AiTravelAssistantDbContext(DbContextOptions<AiTravelAssistantDbContext> options)
    : DbContext(options)
{
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<TravelService> TravelServices => Set<TravelService>();
    public DbSet<SupplierOffer> SupplierOffers => Set<SupplierOffer>();
    public DbSet<MarketPriceObservation> MarketPriceObservations => Set<MarketPriceObservation>();
    public DbSet<ClientTravelRequest> ClientTravelRequests => Set<ClientTravelRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Supplier>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        });

        modelBuilder.Entity<TravelService>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
            builder.Property(x => x.Destination).HasMaxLength(100).IsRequired();
            builder.Property(x => x.Description).HasMaxLength(2000).IsRequired();
            builder.Property(x => x.MealPlan).HasMaxLength(20);
        });

        modelBuilder.Entity<SupplierOffer>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
            builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            builder.Property(x => x.SourceReference).HasMaxLength(500).IsRequired();
            builder.HasOne(x => x.Supplier).WithMany(x => x.Offers).HasForeignKey(x => x.SupplierId);
            builder.HasOne(x => x.TravelService).WithMany(x => x.Offers).HasForeignKey(x => x.TravelServiceId);
        });

        modelBuilder.Entity<MarketPriceObservation>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Destination).HasMaxLength(100).IsRequired();
            builder.Property(x => x.MealPlan).HasMaxLength(20).IsRequired();
            builder.Property(x => x.Price).HasPrecision(18, 2);
            builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            builder.Property(x => x.Source).HasMaxLength(500).IsRequired();
        });

        modelBuilder.Entity<ClientTravelRequest>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.OriginalText).HasMaxLength(4000).IsRequired();
            builder.Property(x => x.Destination).HasMaxLength(100);
            builder.Property(x => x.MealPlan).HasMaxLength(20);
            builder.Property(x => x.MaxBudgetRub).HasPrecision(18, 2);
            builder.Property(x => x.MissingFieldsJson).HasMaxLength(1000).IsRequired();
        });
    }
}
