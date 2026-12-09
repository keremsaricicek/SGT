using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Handpays;

public sealed record RecordHandpayCommand(
    TenantId TenantId, Guid HandpayId, string AssetNumber, HandpayKind Kind, decimal Amount, string Currency, decimal TaxPercent, Guid? PlayerId,
    DateTimeOffset OccurredAt, string Note, AuditContext Audit);

/// <summary>
/// El ödemesi kaydı (Pending). HandpayId istemci idempotency anahtarıdır: aynı içerikle tekrar aynı kaydı döner, farklı içerikle
/// <see cref="SlotErrors.DuplicateRequestMismatch"/>. Kayıt dört göz onayı olmadan ödemeye gitmez.
/// </summary>
public sealed class RecordHandpayHandler(IHandpayRepository handpays, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordHandpayCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordHandpayCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = clock.UtcNow;
        var request = Handpay.Request(
            command.HandpayId, command.TenantId, command.AssetNumber, command.Kind, command.Amount, command.Currency, command.TaxPercent, command.PlayerId,
            command.OccurredAt, command.Note, command.Audit, now);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (await handpays.Get(command.TenantId, command.HandpayId, ct) is { } existing)
        {
            var h = request.Value;
            return existing.AssetNumber == h.AssetNumber && existing.Kind == h.Kind && existing.Gross == h.Gross && existing.TaxPercent == h.TaxPercent
                && existing.PlayerId == h.PlayerId && existing.OccurredAt.ToUnixTimeMilliseconds() == h.OccurredAt.ToUnixTimeMilliseconds()
                ? existing.Id
                : SlotErrors.DuplicateRequestMismatch;
        }

        handpays.Add(request.Value);
        outbox.Add(SlotAuditEvents.Change(
            command.TenantId, command.Audit, "HandpayRecorded",
            FormattableString.Invariant($"{request.Value.AssetNumber} {request.Value.Kind} {request.Value.Gross.Amount} {request.Value.Gross.Currency} kesinti %{request.Value.TaxPercent}"), now));
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public sealed record DecideHandpayCommand(TenantId TenantId, Guid HandpayId, bool Approve, AuditContext Audit);

/// <summary>Dört göz kararı: kaydeden karar veremez. Onay <see cref="HandpayApprovedV1"/> üretir (Finance bekleyen kasa ödemesi açar).</summary>
public sealed class DecideHandpayHandler(IHandpayRepository handpays, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DecideHandpayCommand>
{
    public async Task<Result> Handle(DecideHandpayCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var handpay = await handpays.Get(command.TenantId, command.HandpayId, ct);
        if (handpay is null)
        {
            return SlotErrors.HandpayNotFound;
        }

        var now = clock.UtcNow;
        var decided = handpay.Decide(command.Audit, command.Approve, now);
        if (decided.IsFailure)
        {
            return decided;
        }

        handpays.Update(handpay);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, command.Approve ? "HandpayApproved" : "HandpayRejected", handpay.Id.ToString(), now));
        if (command.Approve)
        {
            outbox.Add(new HandpayApprovedV1(
                Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, handpay.Id, handpay.AssetNumber, handpay.Kind.ToString(),
                handpay.Gross.Currency, handpay.Gross.Amount, handpay.TaxPercent, handpay.TaxAmount, handpay.Net.Amount, handpay.PlayerId));
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListHandpaysQuery(TenantId TenantId, HandpayStatus? Status, int Take = 100);

public sealed record HandpayView(
    Guid HandpayId, string AssetNumber, string Kind, string Currency, decimal GrossAmount, decimal TaxPercent, decimal TaxAmount, decimal NetAmount, Guid? PlayerId,
    DateTimeOffset OccurredAt, string Note, string Status, DateTimeOffset RequestedAt, Guid RequestedBy, DateTimeOffset? DecidedAt, DateTimeOffset? PaidAt);

public sealed class ListHandpaysHandler(IHandpayRepository handpays) : IQueryHandler<ListHandpaysQuery, IReadOnlyList<HandpayView>>
{
    public async Task<IReadOnlyList<HandpayView>> Handle(ListHandpaysQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await handpays.List(query.TenantId, query.Status, Math.Clamp(query.Take, 1, 200), ct))
            .Select(h => new HandpayView(
                h.Id, h.AssetNumber, h.Kind.ToString(), h.Gross.Currency, h.Gross.Amount, h.TaxPercent, h.TaxAmount, h.Net.Amount, h.PlayerId, h.OccurredAt, h.Note,
                h.Status.ToString(), h.RequestedAt, h.RequestAudit.Actor.Value, h.Decision.DecidedAt, h.PaidAt)).ToList();
    }
}

/// <summary>
/// Finance kasa ödemesi tamamlanınca (StaffPayoutChangedV1, Kind Handpay, Applied) el ödemesini Paid yapar. Inbox idempotent; bilinmeyen kayıt
/// yok sayılmaz (hata → yeniden deneme / dead-letter) çünkü onaylı el ödemesi olmadan ödeme açılmaz.
/// </summary>
public sealed class HandpayPaidConsumer(IHandpayRepository handpays, ISlotInbox inbox, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork)
    : IIntegrationEventHandler<StaffPayoutChangedV1>
{
    private const string HandlerName = nameof(HandpayPaidConsumer);

    public async Task Handle(StaffPayoutChangedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (e.Kind != "Handpay" || e.Change != "Applied")
        {
            return;
        }

        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        var handpay = await handpays.Get(e.TenantId, e.SourceId, ct)
            ?? throw new InvalidOperationException($"Ödenen el ödemesi bulunamadı: {e.SourceId}");
        var paid = handpay.MarkPaid(e.OccurredAt);
        if (paid.IsFailure)
        {
            throw new InvalidOperationException($"El ödemesi ödendi işaretlenemedi: {paid.Error.Code}");
        }

        handpays.Update(handpay);
        outbox.Add(SlotAuditEvents.Change(e.TenantId, e.Audit, "HandpayPaid", handpay.Id.ToString(), e.OccurredAt));
        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}
