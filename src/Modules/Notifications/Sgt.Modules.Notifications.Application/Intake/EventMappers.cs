using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Notifications.Contracts;
using Sgt.Modules.Slot.Contracts;

namespace Sgt.Modules.Notifications.Application.Intake;

/// <summary>Onay bekleyen comp: onay yetkisi olanlara uyarı.</summary>
public sealed class CompPendingConsumer(NotificationIntake intake) : IIntegrationEventHandler<DirectCompChangedV1>
{
    public Task Handle(DirectCompChangedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        return e.Change != "PendingApproval"
            ? Task.CompletedTask
            : intake.Accept(
                new NotificationRequestedV1(
                    e.EventId, e.CorrelationId, e.OccurredAt, e.TenantId, NotificationKinds.ApprovalPending, "Warning", "Onay bekleyen comp",
                    $"{e.Kind} comp {e.Amount} {e.Currency} onayınızı bekliyor.", null, "loyalty.comp:approve", $"comp:{e.CompId}"),
                nameof(CompPendingConsumer), ct);
    }
}

/// <summary>Kumbara sayım farkı eşiği aştı.</summary>
public sealed class DropVarianceConsumer(NotificationIntake intake) : IIntegrationEventHandler<SlotDropCountedV1>
{
    public Task Handle(SlotDropCountedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        return !e.OverThreshold || e.Reverses is not null
            ? Task.CompletedTask
            : intake.Accept(
                new NotificationRequestedV1(
                    e.EventId, e.CorrelationId, e.OccurredAt, e.TenantId, NotificationKinds.CountVariance, "Warning", "Sayım farkı eşiği aştı",
                    $"{e.AssetNumber}: sayılan {e.Counted} {e.Currency}, fark {e.Variance}.", null, "slot.drop_count:view", $"drop:{e.CountId}"),
                nameof(DropVarianceConsumer), ct);
    }
}

/// <summary>Progressive jackpot vuruldu.</summary>
public sealed class ProgressiveHitConsumer(NotificationIntake intake) : IIntegrationEventHandler<ProgressiveJackpotHitV1>
{
    public Task Handle(ProgressiveJackpotHitV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        return intake.Accept(
            new NotificationRequestedV1(
                e.EventId, e.CorrelationId, e.OccurredAt, e.TenantId, NotificationKinds.JackpotHit, "Info", $"Jackpot vuruldu: {e.Code}",
                $"{e.AssetNumber}: {e.AwardedAmount} {e.Currency}.", null, "slot.progressive:view", $"hit:{e.HitId}"),
            nameof(ProgressiveHitConsumer), ct);
    }
}
