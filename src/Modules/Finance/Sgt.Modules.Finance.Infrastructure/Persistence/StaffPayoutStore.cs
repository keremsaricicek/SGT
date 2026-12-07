using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class StaffPayoutRepository(FinanceDbContext db, IntegrationEventSerializer serializer) : IStaffPayoutRepository
{
    public async Task<StaffPayout?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var r = await db.StaffPayouts.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Id == id, ct);
        return r is null ? null : ToDomain(r);
    }

    public async Task LockForApply(TenantId tenantId, Guid id, CancellationToken ct)
    {
        // Satır kilidi açık transaction'a bağlıdır; FinanceUnitOfWork.Commit aynı transaction'ı yazımla birlikte tamamlar.
        // Eşzamanlı ikinci "uygula" burada bekler, sonra güncel (Applied) durumu okur: vardiya hareketi ikinci kez yazılmaz.
        await db.Database.BeginTransactionAsync(ct);
        var tenant = tenantId.Value;
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM finance.staff_payouts WHERE tenant_id = {tenant} AND id = {id} FOR UPDATE", ct);
    }

    public void Add(StaffPayout p)
    {
        ArgumentNullException.ThrowIfNull(p);
        db.StaffPayouts.Add(new StaffPayoutRow
        {
            TenantId = p.TenantId.Value, Id = p.Id, Kind = p.Kind.ToString(), SourceId = p.SourceId, Currency = p.Amount.Currency, Amount = p.Amount.Amount,
            ActorId = p.Audit.Actor.Value, Terminal = p.Audit.Terminal, ReasonCode = p.Audit.Reason.Value, CorrelationId = p.Audit.CorrelationId,
            OccurredAt = p.OccurredAt, ReceivedAt = p.ReceivedAt, Status = p.Status.ToString(), Method = p.Method?.ToString(), ShiftId = p.ShiftId, ErrorCode = p.ErrorCode, ResolvedAt = p.ResolvedAt,
        });
        db.Set<OutboxMessage>().Add(serializer.ToOutbox(Event(p, p.Audit, p.ReceivedAt, p.Status, p.Method, p.ShiftId, p.ErrorCode)));
    }

    public async Task MarkApplied(StaffPayout original, StaffPayoutMethod method, Guid? shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(audit);
        var row = await db.StaffPayouts.SingleOrDefaultAsync(r => r.TenantId == original.TenantId.Value && r.Id == original.Id, ct);
        if (row is null || row.Status != nameof(StaffPayoutStatus.Pending))
        {
            // Eşzamanlı uygulama zaten karara bağladı: sessizce geçmek vardiya hareketinin ikinci kez yazılmasına yol açardı; tüm birim geri alınır.
            throw new ConcurrencyConflictException("Personel ödemesi aynı anda başka bir istekle karara bağlandı; güncel durumla yeniden deneyin.");
        }

        row.Status = nameof(StaffPayoutStatus.Applied);
        row.Method = method.ToString();
        row.ShiftId = shiftId;
        row.ResolvedAt = at;
        row.ResolvedBy = audit.Actor.Value;
        row.ResolvedTerminal = audit.Terminal;
        row.ResolvedReasonCode = audit.Reason.Value;
        row.ResolvedCorrelationId = audit.CorrelationId;
        db.Set<OutboxMessage>().Add(serializer.ToOutbox(Event(original, audit, at, StaffPayoutStatus.Applied, method, shiftId, null)));
    }

    private static StaffPayoutChangedV1 Event(StaffPayout p, AuditContext audit, DateTimeOffset at, StaffPayoutStatus status, StaffPayoutMethod? method, Guid? shiftId, string? error) => new(
        Guid.NewGuid(), audit.CorrelationId, at, p.TenantId, audit, p.Id, p.Kind.ToString(), p.SourceId, status.ToString(), p.Amount.Currency, p.Amount.Amount, method?.ToString(), shiftId, error);

    private static StaffPayout ToDomain(StaffPayoutRow r) => new(
        new TenantId(r.TenantId), r.Id, Enum.Parse<StaffPayoutKind>(r.Kind), r.SourceId, Money.Of(r.Amount, r.Currency),
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.OccurredAt, r.ReceivedAt,
        Enum.Parse<StaffPayoutStatus>(r.Status), r.Method is null ? null : Enum.Parse<StaffPayoutMethod>(r.Method), r.ShiftId, r.ErrorCode, r.ResolvedAt);
}

internal sealed class StaffPayoutQuery(FinanceDbContext db) : IStaffPayoutQuery
{
    public async Task<IReadOnlyList<StaffPayoutView>> List(TenantId tenantId, StaffPayoutFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.StaffPayouts.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        query = filter.Scope switch
        {
            StaffPayoutScope.Handpay => query.Where(r => r.Kind == "Handpay"),
            StaffPayoutScope.Tito => query.Where(r => r.Kind == "Tito"),
            _ => query.Where(r => r.Kind != "Handpay" && r.Kind != "Tito"),
        };
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (filter.BeforeReceivedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(r => r.ReceivedAt < at || (r.ReceivedAt == at && r.Id.CompareTo(beforeId) < 0));
        }

        return await query.OrderByDescending(r => r.ReceivedAt).ThenByDescending(r => r.Id).Take(filter.Take)
            .Select(r => new StaffPayoutView(r.Id, r.Kind, r.SourceId, r.Currency, r.Amount, r.Status, r.Method, r.ErrorCode, r.ShiftId, r.OccurredAt, r.ReceivedAt, r.ResolvedAt))
            .ToListAsync(ct);
    }
}
