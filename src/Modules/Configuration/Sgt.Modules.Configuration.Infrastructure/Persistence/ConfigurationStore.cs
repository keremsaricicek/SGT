using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Configuration.Application.Ports;
using Sgt.Modules.Configuration.Domain;

namespace Sgt.Modules.Configuration.Infrastructure.Persistence;

internal sealed class ExchangeRateStore(ConfigurationDbContext db) : IExchangeRateStore
{
    public void Add(ExchangeRate rate) => db.ExchangeRates.Add(new ExchangeRateRow
    {
        Id = rate.Id,
        TenantId = rate.TenantId.Value,
        Currency = rate.Currency,
        Buy = rate.Buy,
        Sell = rate.Sell,
        EffectiveFrom = rate.EffectiveFrom,
        ActorId = rate.Audit.Actor.Value,
        Terminal = rate.Audit.Terminal,
        ReasonCode = rate.Audit.Reason.Value,
        CorrelationId = rate.Audit.CorrelationId,
    });

    public async Task<ExchangeRate?> LatestBefore(TenantId tenantId, string currency, DateTimeOffset at, CancellationToken ct)
    {
        var row = await db.ExchangeRates.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.Currency == currency && r.EffectiveFrom <= at)
            .OrderByDescending(r => r.EffectiveFrom)
            .FirstOrDefaultAsync(ct);

        return row is null
            ? null
            : ExchangeRate.Restore(row.Id, new TenantId(row.TenantId), row.Currency, row.Buy, row.Sell, row.EffectiveFrom,
                new AuditContext(new UserId(row.ActorId), row.Terminal, ReasonCode.Of(row.ReasonCode), row.CorrelationId));
    }
}

internal sealed class TenantMarkerStore(ConfigurationDbContext db) : ITenantMarkerStore
{
    public void Add(TenantMarker marker) => db.TenantMarkers.Add(new TenantMarkerRow
    {
        TenantId = marker.TenantId.Value,
        Code = marker.Code,
        SetAt = marker.SetAt,
        ActorId = marker.Audit.Actor.Value,
        Terminal = marker.Audit.Terminal,
        ReasonCode = marker.Audit.Reason.Value,
        CorrelationId = marker.Audit.CorrelationId,
    });

    public Task<bool> Exists(TenantId tenantId, string code, CancellationToken ct) =>
        db.TenantMarkers.AnyAsync(m => m.TenantId == tenantId.Value && m.Code == code, ct);
}

internal sealed class CodeListStore(ConfigurationDbContext db) : ICodeListStore
{
    private readonly Dictionary<(string List, string Code), CodeListEntryRow> _tracked = [];

    public async Task<CodeListEntry?> Get(TenantId tenantId, string list, string code, CancellationToken ct)
    {
        var row = await db.CodeListEntries.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.ListKind == list && r.Code == code, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[(row.ListKind, row.Code)] = row;
        return ToDomain(row);
    }

    public async Task<IReadOnlyList<CodeListEntry>> List(TenantId tenantId, string list, bool includeInactive, CancellationToken ct) =>
        (await db.CodeListEntries.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.ListKind == list && (includeInactive || r.IsActive))
            .OrderBy(r => r.SortOrder).ThenBy(r => r.Code)
            .ToListAsync(ct)).Select(ToDomain).ToList();

    public void Add(CodeListEntry entry)
    {
        var row = new CodeListEntryRow { TenantId = entry.TenantId.Value, ListKind = entry.List, Code = entry.Code, CreatedAt = entry.CreatedAt };
        Copy(entry, row);
        db.CodeListEntries.Add(row);
        _tracked[(row.ListKind, row.Code)] = row;
    }

    public void Update(CodeListEntry entry)
    {
        if (_tracked.TryGetValue((entry.List, entry.Code), out var row))
        {
            Copy(entry, row);
        }
    }

    private static void Copy(CodeListEntry e, CodeListEntryRow r)
    {
        r.NameTr = e.NameTr;
        r.NameEn = e.NameEn;
        r.SortOrder = e.SortOrder;
        r.IsActive = e.IsActive;
        r.UpdatedAt = e.UpdatedAt;
        r.ActorId = e.LastAudit.Actor.Value;
        r.Terminal = e.LastAudit.Terminal;
        r.ReasonCode = e.LastAudit.Reason.Value;
        r.CorrelationId = e.LastAudit.CorrelationId;
    }

    private static CodeListEntry ToDomain(CodeListEntryRow r) => CodeListEntry.Restore(
        new TenantId(r.TenantId), r.ListKind, r.Code, r.NameTr, r.NameEn, r.SortOrder, r.IsActive, r.CreatedAt, r.UpdatedAt,
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId));
}

internal sealed class ConfigurationOutbox(ConfigurationDbContext db, IntegrationEventSerializer serializer) : IConfigurationOutbox
{
    public void Add(IIntegrationEvent integrationEvent) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(integrationEvent));
}

internal sealed class ConfigurationUnitOfWork(ConfigurationDbContext db) : IConfigurationUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Kayıt aynı anda başka bir işlemle değiştirildi.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Ör. aynı tenant işareti iki istekte aynı anda konmaya çalışıldı (Exists ikisinde de false gördü).
            throw new ConcurrencyConflictException("Aynı kayıt aynı anda başka bir istekle eklendi.", e);
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<ConfigurationDbContext>
{
    public ConfigurationDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ConfigurationDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", ConfigurationDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
