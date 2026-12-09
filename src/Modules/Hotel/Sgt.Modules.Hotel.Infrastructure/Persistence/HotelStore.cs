using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Hotel.Application.Ports;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

/// <summary>İstek kapsamında okunan/eklenen aggregate'ler ve ilgili satırları; UnitOfWork bunları tek işlemde yazar. Alanlar partial dosyalarda genişler.</summary>
internal sealed partial class TrackedHotel
{
    public Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? Transaction { get; set; }
}

internal sealed partial class HotelUnitOfWork(HotelDbContext db, TrackedHotel tracked, IntegrationEventSerializer serializer, IPersonalDataProtector protector) : IHotelUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        SyncSetup();
        SyncReservations();
        SyncFolios();
        SyncOperations();
        SyncCasino();
        SyncBilling();
        SyncFrontOffice();
        SyncSchedule();

        try
        {
            await db.SaveChangesAsync(ct);
            if (tracked.Transaction is { } transaction)
            {
                await transaction.CommitAsync(ct);
                await transaction.DisposeAsync();
                tracked.Transaction = null;
            }
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Otel kaydı aynı anda değişti; tekrar deneyin.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı kayıt aynı anda oluşturuldu; tekrar deneyin.", e);
        }
    }

    private void Add(IIntegrationEvent e) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(e));
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<HotelDbContext>
{
    public HotelDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<HotelDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", HotelDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
