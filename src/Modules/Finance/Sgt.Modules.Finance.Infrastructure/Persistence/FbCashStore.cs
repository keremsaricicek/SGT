using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class FbCashReceiptRepository(FinanceDbContext db, IntegrationEventSerializer serializer) : IFbCashReceiptRepository
{
    public async Task<FbCashReceipt?> Get(TenantId tenantId, Guid paymentId, CancellationToken ct)
    {
        var r = await db.FbCashReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.PaymentId == paymentId, ct);
        return r is null ? null : ToDomain(r);
    }

    public void Add(FbCashReceipt r)
    {
        ArgumentNullException.ThrowIfNull(r);
        db.FbCashReceipts.Add(new FbCashReceiptRow
        {
            TenantId = r.TenantId.Value, PaymentId = r.PaymentId, TabId = r.TabId, Currency = r.Amount.Currency, Amount = r.Amount.Amount,
            ActorId = r.Audit.Actor.Value, Terminal = r.Audit.Terminal, ReasonCode = r.Audit.Reason.Value, CorrelationId = r.Audit.CorrelationId,
            OccurredAt = r.OccurredAt, ReceivedAt = r.ReceivedAt, Status = r.Status.ToString(), ShiftId = r.ShiftId, ErrorCode = r.ErrorCode, ResolvedAt = r.ResolvedAt,
        });
        db.Set<OutboxMessage>().Add(serializer.ToOutbox(Event(r, r.Audit, r.ReceivedAt, r.Status, r.ShiftId, r.ErrorCode)));
    }

    public async Task LockForApply(TenantId tenantId, Guid paymentId, CancellationToken ct)
    {
        // Satır kilidi açık transaction'a bağlıdır; FinanceUnitOfWork.Commit aynı transaction'ı yazımla birlikte tamamlar.
        await db.Database.BeginTransactionAsync(ct);
        var tenant = tenantId.Value;
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM finance.fb_cash_receipts WHERE tenant_id = {tenant} AND payment_id = {paymentId} FOR UPDATE", ct);
    }

    public async Task MarkApplied(FbCashReceipt original, Guid shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(audit);
        var row = await db.FbCashReceipts.SingleOrDefaultAsync(r => r.TenantId == original.TenantId.Value && r.PaymentId == original.PaymentId, ct);
        if (row is null || row.Status != nameof(FbCashReceiptStatus.Pending))
        {
            // Eşzamanlı uygulama zaten karara bağladı: sessizce geçmek çekmece girişinin ikinci kez yazılmasına yol açardı; tüm birim geri alınır.
            throw new ConcurrencyConflictException("F&B nakit tahsilatı aynı anda başka bir istekle karara bağlandı; güncel durumla yeniden deneyin.");
        }

        row.Status = nameof(FbCashReceiptStatus.Applied);
        row.ShiftId = shiftId;
        row.ResolvedAt = at;
        row.ResolvedBy = audit.Actor.Value;
        row.ResolvedTerminal = audit.Terminal;
        row.ResolvedReasonCode = audit.Reason.Value;
        row.ResolvedCorrelationId = audit.CorrelationId;
        db.Set<OutboxMessage>().Add(serializer.ToOutbox(Event(original, audit, at, FbCashReceiptStatus.Applied, shiftId, null)));
    }

    private static FbCashReceiptChangedV1 Event(FbCashReceipt r, AuditContext audit, DateTimeOffset at, FbCashReceiptStatus status, Guid? shiftId, string? error) => new(
        Guid.NewGuid(), audit.CorrelationId, at, r.TenantId, audit, r.PaymentId, r.TabId, status.ToString(), r.Amount.Currency, r.Amount.Amount, shiftId, error);

    private static FbCashReceipt ToDomain(FbCashReceiptRow r) => new(
        new TenantId(r.TenantId), r.PaymentId, r.TabId, Money.Of(r.Amount, r.Currency),
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.OccurredAt, r.ReceivedAt,
        Enum.Parse<FbCashReceiptStatus>(r.Status), r.ShiftId, r.ErrorCode, r.ResolvedAt);
}

internal sealed class FbCashReceiptQuery(FinanceDbContext db) : IFbCashReceiptQuery
{
    public async Task<IReadOnlyList<FbCashReceiptView>> List(TenantId tenantId, FbCashReceiptFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.FbCashReceipts.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (filter.BeforeReceivedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(r => r.ReceivedAt < at || (r.ReceivedAt == at && r.PaymentId.CompareTo(beforeId) < 0));
        }

        return await query.OrderByDescending(r => r.ReceivedAt).ThenByDescending(r => r.PaymentId).Take(filter.Take)
            .Select(r => new FbCashReceiptView(r.PaymentId, r.TabId, r.Currency, r.Amount, r.Status, r.ErrorCode, r.ShiftId, r.OccurredAt, r.ReceivedAt, r.ResolvedAt))
            .ToListAsync(ct);
    }
}
