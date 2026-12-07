using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Tito;

public sealed record IssueTitoCommand(
    TenantId TenantId, Guid TicketId, string ValidationNumber, string AssetNumber, decimal Amount, string Currency, DateTimeOffset IssuedAt, int ValidityDays, AuditContext Audit);

/// <summary>
/// Bilet basımı kaydı (elle giriş: ayrı sıkı izin). Bilet kayıtlı bir makineye ve onun para birimine bağlıdır; aksi reddedilir. TicketId istemci idempotency anahtarıdır: aynı içerik aynı bileti döner, farklı içerik <see cref="SlotErrors.DuplicateRequestMismatch"/>;
/// doğrulama numarası başka biletteyse <see cref="SlotErrors.TitoValidationTaken"/>.
/// </summary>
public sealed class IssueTitoHandler(ITitoRepository tickets, ISlotMachineRepository machines, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<IssueTitoCommand, Guid>
{
    public async Task<Result<Guid>> Handle(IssueTitoCommand c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var now = clock.UtcNow;
        var request = TitoTicket.Issue(c.TicketId, c.TenantId, c.ValidationNumber, c.AssetNumber, c.Amount, c.Currency, c.IssuedAt, c.ValidityDays, c.Audit, now);
        if (request.IsFailure)
        {
            return request.Error;
        }

        var t = request.Value;
        var machine = await machines.GetByAsset(c.TenantId, t.AssetNumber, ct);
        if (machine is null || machine.Currency != t.Amount.Currency)
        {
            return SlotErrors.TitoMachineMismatch;
        }

        if (await tickets.Get(c.TenantId, c.TicketId, ct) is { } existing)
        {
            return existing.ValidationNumber == t.ValidationNumber && existing.AssetNumber == t.AssetNumber && existing.Amount == t.Amount
                && existing.IssuedAt.ToUnixTimeMilliseconds() == t.IssuedAt.ToUnixTimeMilliseconds() && existing.ExpiresAt.ToUnixTimeMilliseconds() == t.ExpiresAt.ToUnixTimeMilliseconds()
                ? existing.Id
                : SlotErrors.DuplicateRequestMismatch;
        }

        if (await tickets.GetByValidation(c.TenantId, t.ValidationNumber, ct) is not null)
        {
            return SlotErrors.TitoValidationTaken;
        }

        tickets.Add(t);
        outbox.Add(SlotAuditEvents.Change(c.TenantId, c.Audit, "TitoIssued", FormattableString.Invariant($"{t.AssetNumber} {t.Amount.Amount} {t.Amount.Currency} son kullanım {t.ExpiresAt:O}"), now));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return SlotErrors.TitoValidationTaken; // eşzamanlı aynı numara/kimlik
        }

        return t.Id;
    }
}

public sealed record RedeemTitoCommand(TenantId TenantId, string ValidationNumber, AuditContext Audit);

public sealed record TitoRedemption(Guid TicketId, string Currency, decimal Amount, bool NeedsApproval);

/// <summary>
/// Kasada bozdurma isteği (doğrulama numarasıyla; bileti basan bozduramaz). Eşik altında bilet RedeemPending olur ve <see cref="TitoRedemptionRequestedV1"/>
/// Finance'te bekleyen nakit ödemesi açar; eşik (<see cref="TitoTicket.ApprovalThreshold"/>) üstünde RedeemApproval olur ve ikinci kişi onaylayana dek ödeme açılmaz.
/// Kasiyer ödemeyi açık vardiyasından yapar. Aynı bilet için tekrar istek etkisizdir (aynı sonuç, ikinci olay yok); süresi dolmuş/iptal/ödenmiş bilet reddedilir.
/// </summary>
public sealed class RedeemTitoHandler(ITitoRepository tickets, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<RedeemTitoCommand, TitoRedemption>
{
    public async Task<Result<TitoRedemption>> Handle(RedeemTitoCommand c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var number = TitoTicket.NormalizeValidation(c.ValidationNumber);
        var ticket = number is null ? null : await tickets.GetByValidation(c.TenantId, number, ct);
        if (ticket is null)
        {
            return SlotErrors.TitoNotFound;
        }

        var now = clock.UtcNow;
        var moved = ticket.RequestRedeem(c.Audit, now);
        if (moved.IsFailure)
        {
            return moved.Error;
        }

        var result = new TitoRedemption(ticket.Id, ticket.Amount.Currency, ticket.Amount.Amount, ticket.Status == TitoStatus.RedeemApproval);
        if (!moved.Value)
        {
            return result;
        }

        tickets.Update(ticket);
        outbox.Add(SlotAuditEvents.Change(c.TenantId, c.Audit, result.NeedsApproval ? "TitoRedeemApprovalRequested" : "TitoRedeemRequested", ticket.Id.ToString(), now));
        if (!result.NeedsApproval)
        {
            outbox.Add(new TitoRedemptionRequestedV1(Guid.NewGuid(), c.Audit.CorrelationId, now, c.TenantId, c.Audit, ticket.Id, ticket.Amount.Currency, ticket.Amount.Amount));
        }

        await unitOfWork.Commit(ct);
        return result;
    }
}

public sealed record DecideTitoRedeemCommand(TenantId TenantId, Guid TicketId, bool Approve, AuditContext Audit);

/// <summary>Eşik üstü bozdurma kararı (dört göz): onay bekleyen nakit ödemesini açar (<see cref="TitoRedemptionRequestedV1"/>); red bileti Issued'a döndürür.</summary>
public sealed class DecideTitoRedeemHandler(ITitoRepository tickets, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DecideTitoRedeemCommand>
{
    public async Task<Result> Handle(DecideTitoRedeemCommand c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var ticket = await tickets.Get(c.TenantId, c.TicketId, ct);
        if (ticket is null)
        {
            return SlotErrors.TitoNotFound;
        }

        var now = clock.UtcNow;
        var decided = ticket.DecideRedeem(c.Audit, c.Approve, now);
        if (decided.IsFailure)
        {
            return decided;
        }

        tickets.Update(ticket);
        outbox.Add(SlotAuditEvents.Change(c.TenantId, c.Audit, c.Approve ? "TitoRedeemApproved" : "TitoRedeemRejected", ticket.Id.ToString(), now));
        if (c.Approve)
        {
            outbox.Add(new TitoRedemptionRequestedV1(Guid.NewGuid(), c.Audit.CorrelationId, now, c.TenantId, c.Audit, ticket.Id, ticket.Amount.Currency, ticket.Amount.Amount));
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record RedeemTitoAtMachineCommand(TenantId TenantId, string ValidationNumber, string AssetNumber, AuditContext Audit);

/// <summary>Bilet makineye kredi olarak girdi (nakit yok, Finance etkisi yok). Aynı makineyle tekrar etkisiz.</summary>
public sealed class RedeemTitoAtMachineHandler(ITitoRepository tickets, ISlotMachineRepository machines, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RedeemTitoAtMachineCommand>
{
    public async Task<Result> Handle(RedeemTitoAtMachineCommand c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var number = TitoTicket.NormalizeValidation(c.ValidationNumber);
        var ticket = number is null ? null : await tickets.GetByValidation(c.TenantId, number, ct);
        if (ticket is null)
        {
            return SlotErrors.TitoNotFound;
        }

        if (await machines.GetByAsset(c.TenantId, c.AssetNumber ?? string.Empty, ct) is null)
        {
            return SlotErrors.MachineNotFound;
        }

        var now = clock.UtcNow;
        var moved = ticket.RedeemAtMachine(c.AssetNumber, now);
        if (moved.IsFailure)
        {
            return moved.Error;
        }

        if (moved.Value)
        {
            tickets.Update(ticket);
            outbox.Add(SlotAuditEvents.Change(c.TenantId, c.Audit, "TitoMachineRedeemed", $"{ticket.Id} {ticket.MachineAsset}", now));
            await unitOfWork.Commit(ct);
        }

        return Result.Success();
    }
}

public sealed record RequestTitoVoidCommand(TenantId TenantId, Guid TicketId, string Note, AuditContext Audit);

/// <summary>İptal isteği (dört göz): bilet onaya kadar bozdurulamaz. Tek sefer.</summary>
public sealed class RequestTitoVoidHandler(ITitoRepository tickets, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<RequestTitoVoidCommand>
{
    public async Task<Result> Handle(RequestTitoVoidCommand c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var ticket = await tickets.Get(c.TenantId, c.TicketId, ct);
        if (ticket is null)
        {
            return SlotErrors.TitoNotFound;
        }

        var now = clock.UtcNow;
        var result = ticket.RequestVoid(c.Note, c.Audit, now);
        if (result.IsFailure)
        {
            return result;
        }

        tickets.Update(ticket);
        outbox.Add(SlotAuditEvents.Change(c.TenantId, c.Audit, "TitoVoidRequested", ticket.Id.ToString(), now));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record DecideTitoVoidCommand(TenantId TenantId, Guid TicketId, bool Approve, AuditContext Audit);

public sealed class DecideTitoVoidHandler(ITitoRepository tickets, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DecideTitoVoidCommand>
{
    public async Task<Result> Handle(DecideTitoVoidCommand c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var ticket = await tickets.Get(c.TenantId, c.TicketId, ct);
        if (ticket is null)
        {
            return SlotErrors.TitoNotFound;
        }

        var now = clock.UtcNow;
        var result = ticket.DecideVoid(c.Audit, c.Approve, now);
        if (result.IsFailure)
        {
            return result;
        }

        tickets.Update(ticket);
        outbox.Add(SlotAuditEvents.Change(c.TenantId, c.Audit, c.Approve ? "TitoVoided" : "TitoVoidRejected", $"{ticket.Id} {ticket.Amount.Amount} {ticket.Amount.Currency}", now));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ExpireTitoCommand(TenantId TenantId, AuditContext Audit);

public sealed record ExpireTitoReport(int Expired, bool MoreRemaining);

/// <summary>
/// Süre dolumu: süresi geçmiş Issued biletleri Expired yapar. Deterministik (yalnız durum + zaman), partiler halinde commit; ikinci çalıştırma etkisiz.
/// Bir çağrıda en çok 10 parti × 500 bilet; kalan varsa MoreRemaining. Eşzamanlı ikinci çalıştırma sürüm çakışmasıyla 409.
/// </summary>
public sealed class ExpireTitoHandler(ITitoRepository tickets, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<ExpireTitoCommand, ExpireTitoReport>
{
    public const int BatchSize = 500;
    public const int MaxBatches = 10;

    public async Task<Result<ExpireTitoReport>> Handle(ExpireTitoCommand c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var now = clock.UtcNow;
        var total = 0;
        for (var batch = 0; batch < MaxBatches; batch++)
        {
            var due = await tickets.ListDueForExpiry(c.TenantId, now, BatchSize, ct);
            if (due.Count == 0)
            {
                return new ExpireTitoReport(total, false);
            }

            foreach (var ticket in due.Where(t => t.Expire(now)))
            {
                tickets.Update(ticket);
                outbox.Add(SlotAuditEvents.Change(c.TenantId, c.Audit, "TitoExpired", FormattableString.Invariant($"{ticket.Id} {ticket.Amount.Amount} {ticket.Amount.Currency}"), now));
                total++;
            }

            await unitOfWork.Commit(ct);
        }

        return new ExpireTitoReport(total, true);
    }
}

public sealed record ListTitoQuery(TenantId TenantId, TitoStatus? Status, int Take = 100);

public sealed record TitoView(
    Guid TicketId, string ValidationNumber, string AssetNumber, string Currency, decimal Amount, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt, string Status,
    DateTimeOffset? PaidAt, string? MachineAsset, string? VoidNote, Guid IssuedBy);

public sealed class ListTitoHandler(ITitoRepository tickets) : IQueryHandler<ListTitoQuery, IReadOnlyList<TitoView>>
{
    public async Task<IReadOnlyList<TitoView>> Handle(ListTitoQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await tickets.List(query.TenantId, query.Status, Math.Clamp(query.Take, 1, 200), ct)).Select(t => new TitoView(
            t.Id, t.ValidationNumber, t.AssetNumber, t.Amount.Currency, t.Amount.Amount, t.IssuedAt, t.ExpiresAt, t.Status.ToString(), t.PaidAt, t.MachineAsset, t.VoidNote,
            t.IssueAudit.Actor.Value)).ToList();
    }
}

public sealed record TitoReconciliationQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

/// <summary>
/// Para birimi başına mutabakat: basılan = kasadan ödenen + makineye girenler + iptal + süresi dolan + ödeme bekleyen + iptal bekleyen + açık (bozdurulabilir)
/// + gecikmiş (süresi geçmiş, henüz expire edilmemiş). Kasadan ödenen tutar Finance'in Tito ödemeleriyle karşılaştırılır (aynı olay kaynağı).
/// </summary>
public sealed record TitoReconciliationLine(
    string Currency, long IssuedCount, decimal Issued, decimal RedeemedAtCage, decimal RedeemedAtMachine, decimal Voided, decimal Expired, decimal RedeemPending,
    decimal VoidPending, decimal Outstanding, decimal Overdue, bool Balanced);

public sealed class TitoReconciliationHandler(ITitoRepository tickets, IClock clock) : IQueryHandler<TitoReconciliationQuery, Result<IReadOnlyList<TitoReconciliationLine>>>
{
    public static readonly TimeSpan MaxRange = TimeSpan.FromDays(366);

    public async Task<Result<IReadOnlyList<TitoReconciliationLine>>> Handle(TitoReconciliationQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.To <= query.From || query.To - query.From > MaxRange)
        {
            return SlotErrors.InvalidRange;
        }

        var rows = await tickets.Summarize(query.TenantId, query.From, query.To, clock.UtcNow, ct);
        IReadOnlyList<TitoReconciliationLine> lines = rows.GroupBy(r => r.Currency).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
        {
            decimal Sum(Func<TitoSummaryRow, bool> f) => g.Where(f).Sum(r => r.Amount);
            var issued = g.Sum(r => r.Amount);
            var cage = Sum(r => r.Status == TitoStatus.Redeemed);
            var machine = Sum(r => r.Status == TitoStatus.RedeemedAtMachine);
            var voided = Sum(r => r.Status == TitoStatus.Voided);
            var expired = Sum(r => r.Status == TitoStatus.Expired);
            var pending = Sum(r => r.Status == TitoStatus.RedeemPending);
            var voidPending = Sum(r => r.Status == TitoStatus.VoidPending);
            var overdue = Sum(r => r.Status == TitoStatus.Issued && r.Overdue);
            var outstanding = Sum(r => r.Status == TitoStatus.Issued && !r.Overdue);
            return new TitoReconciliationLine(
                g.Key, g.Sum(r => r.Count), issued, cage, machine, voided, expired, pending, voidPending, outstanding, overdue,
                issued == cage + machine + voided + expired + pending + voidPending + outstanding + overdue);
        }).ToList();
        return Result.Success(lines);
    }
}

/// <summary>
/// Finance kasa ödemesi tamamlanınca (StaffPayoutChangedV1, Kind Tito, Applied) bileti Redeemed yapar. Inbox idempotent; bilinmeyen bilet hata verir
/// (yeniden deneme / dead-letter) çünkü bozdurma isteği olmadan ödeme açılmaz.
/// </summary>
public sealed class TitoPaidConsumer(ITitoRepository tickets, ISlotInbox inbox, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork) : IIntegrationEventHandler<StaffPayoutChangedV1>
{
    private const string HandlerName = nameof(TitoPaidConsumer);

    public async Task Handle(StaffPayoutChangedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (e.Kind != "Tito" || e.Change != "Applied")
        {
            return;
        }

        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        var ticket = await tickets.Get(e.TenantId, e.SourceId, ct) ?? throw new InvalidOperationException($"Ödenen TITO bileti bulunamadı: {e.SourceId}");
        var paid = ticket.MarkPaid(e.OccurredAt);
        if (paid.IsFailure)
        {
            throw new InvalidOperationException($"TITO bileti ödendi işaretlenemedi: {paid.Error.Code}");
        }

        tickets.Update(ticket);
        outbox.Add(SlotAuditEvents.Change(e.TenantId, e.Audit, "TitoPaid", ticket.Id.ToString(), e.OccurredAt));
        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}
