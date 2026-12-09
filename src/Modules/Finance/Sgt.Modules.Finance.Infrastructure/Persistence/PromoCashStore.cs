using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class PromoCashRepository(FinanceDbContext db, IntegrationEventSerializer serializer) : IPromoCashRepository
{
    public async Task<PromoCashMovement?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var r = await db.PromoCashMovements.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Id == id, ct);
        return r is null ? null : ToDomain(r);
    }

    public async Task LockForApply(TenantId tenantId, Guid id, CancellationToken ct)
    {
        // Satır kilidi açık transaction'a bağlıdır; FinanceUnitOfWork.Commit aynı transaction'ı yazımla birlikte tamamlar.
        // Eşzamanlı ikinci "uygula" burada bekler, sonra güncel (Applied) durumu okur: çekmece hareketi ikinci kez yazılmaz.
        await db.Database.BeginTransactionAsync(ct);
        var tenant = tenantId.Value;
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM finance.promo_cash_movements WHERE tenant_id = {tenant} AND id = {id} FOR UPDATE", ct);
    }

    public void Add(PromoCashMovement m)
    {
        ArgumentNullException.ThrowIfNull(m);
        db.PromoCashMovements.Add(new PromoCashMovementRow
        {
            TenantId = m.TenantId.Value, Id = m.Id, Kind = m.Kind.ToString(), SourceId = m.SourceId, TournamentId = m.TournamentId, PlayerId = m.PlayerId, TryAmount = m.TryAmount,
            Currency = m.Amount.Currency, Amount = m.Amount.Amount, ActorId = m.Audit.Actor.Value, Terminal = m.Audit.Terminal, ReasonCode = m.Audit.Reason.Value,
            CorrelationId = m.Audit.CorrelationId, OccurredAt = m.OccurredAt, ReceivedAt = m.ReceivedAt, Status = m.Status.ToString(), ShiftId = m.ShiftId,
            ErrorCode = m.ErrorCode, ResolvedAt = m.ResolvedAt,
        });
        db.Set<OutboxMessage>().Add(serializer.ToOutbox(Event(m, m.Audit, m.ReceivedAt, m.Status, m.ShiftId, m.ErrorCode)));
    }

    public async Task MarkApplied(PromoCashMovement original, Guid shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(audit);
        var row = await db.PromoCashMovements.SingleOrDefaultAsync(r => r.TenantId == original.TenantId.Value && r.Id == original.Id, ct);
        if (row is null || row.Status != nameof(PromoCashStatus.Pending))
        {
            // Eşzamanlı uygulama zaten karara bağladı: sessizce geçmek çekmece hareketinin ikinci kez yazılmasına yol açardı; tüm birim geri alınır.
            throw new ConcurrencyConflictException("Promosyon nakit hareketi aynı anda başka bir istekle karara bağlandı; güncel durumla yeniden deneyin.");
        }

        row.Status = nameof(PromoCashStatus.Applied);
        row.ShiftId = shiftId;
        row.ResolvedAt = at;
        row.ResolvedBy = audit.Actor.Value;
        row.ResolvedTerminal = audit.Terminal;
        row.ResolvedReasonCode = audit.Reason.Value;
        row.ResolvedCorrelationId = audit.CorrelationId;
        db.Set<OutboxMessage>().Add(serializer.ToOutbox(Event(original, audit, at, PromoCashStatus.Applied, shiftId, null)));
    }

    private static PromoCashMovementChangedV1 Event(PromoCashMovement m, AuditContext audit, DateTimeOffset at, PromoCashStatus status, Guid? shiftId, string? error) => new(
        Guid.NewGuid(), audit.CorrelationId, at, m.TenantId, audit, m.Id, m.Kind.ToString(), m.SourceId, m.TournamentId, m.PlayerId, status.ToString(), m.Amount.Currency, m.Amount.Amount, shiftId, error);

    private static PromoCashMovement ToDomain(PromoCashMovementRow r) => new(
        new TenantId(r.TenantId), r.Id, Enum.Parse<PromoCashKind>(r.Kind), r.SourceId, r.TournamentId, r.PlayerId, Money.Of(r.Amount, r.Currency), r.TryAmount,
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.OccurredAt, r.ReceivedAt,
        Enum.Parse<PromoCashStatus>(r.Status), r.ShiftId, r.ErrorCode, r.ResolvedAt);
}

internal sealed class PromoCashQuery(FinanceDbContext db) : IPromoCashQuery
{
    public async Task<IReadOnlyList<PromoCashView>> List(TenantId tenantId, PromoCashFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.PromoCashMovements.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (filter.Kind is { } kind)
        {
            var kindName = kind.ToString();
            query = query.Where(r => r.Kind == kindName);
        }

        if (filter.BeforeReceivedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(r => r.ReceivedAt < at || (r.ReceivedAt == at && r.Id.CompareTo(beforeId) < 0));
        }

        return await query.OrderByDescending(r => r.ReceivedAt).ThenByDescending(r => r.Id).Take(filter.Take)
            .Select(r => new PromoCashView(r.Id, r.Kind, r.SourceId, r.TournamentId, r.PlayerId, r.Currency, r.Amount, r.TryAmount, r.Status, r.ErrorCode, r.ShiftId, r.OccurredAt, r.ReceivedAt, r.ResolvedAt))
            .ToListAsync(ct);
    }
}
