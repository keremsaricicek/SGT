using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

/// <summary>
/// Otel şeması (S Vista). Folio satırları ve ödemeler append-only'dir (Spec 042); rezervasyon durumları tetikleyiciyle korunur (Spec 041).
/// Alanlar partial dosyalarda spec bazında genişler.
/// </summary>
internal sealed partial class HotelDbContext(DbContextOptions<HotelDbContext> options) : DbContext(options)
{
    public const string Schema = "hotel";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();
        ConfigureSetup(modelBuilder);
        ConfigureFolio(modelBuilder);
        ConfigureOperations(modelBuilder);
        ConfigureCasino(modelBuilder);
        ConfigureBilling(modelBuilder);
        ConfigureFrontOffice(modelBuilder);
    }
}
