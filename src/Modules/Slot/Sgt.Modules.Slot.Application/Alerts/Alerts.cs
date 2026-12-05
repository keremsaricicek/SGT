using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Alerts;

public sealed record ListAlertsQuery(TenantId TenantId, bool OpenOnly = true, int Take = 100);

public sealed record AlertView(Guid AlertId, Guid MachineId, string Kind, string Detail, DateTimeOffset RaisedAt, DateTimeOffset? AcknowledgedAt);

public sealed class ListAlertsHandler(IAlertRepository alerts) : IQueryHandler<ListAlertsQuery, IReadOnlyList<AlertView>>
{
    public async Task<IReadOnlyList<AlertView>> Handle(ListAlertsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var list = await alerts.List(query.TenantId, query.OpenOnly, Math.Clamp(query.Take, 1, 200), ct);
        return list.Select(a => new AlertView(a.Id, a.MachineId, a.Kind.ToString(), a.Detail, a.RaisedAt, a.AcknowledgedAt)).ToList();
    }
}

public sealed record AcknowledgeAlertCommand(TenantId TenantId, Guid AlertId, AuditContext Audit);

/// <summary>Uyarıyı "görüldü" işaretler (tekrarı etkisizdir).</summary>
public sealed class AcknowledgeAlertHandler(IAlertRepository alerts, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<AcknowledgeAlertCommand>
{
    public async Task<Result> Handle(AcknowledgeAlertCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var alert = await alerts.Get(command.TenantId, command.AlertId, ct);
        if (alert is null)
        {
            return SlotErrors.AlertNotFound;
        }

        if (!alert.IsOpen)
        {
            return Result.Success();
        }

        alert.Acknowledge(command.Audit.Actor, clock.UtcNow);
        alerts.Update(alert);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "AlertAcknowledged", alert.Id.ToString(), clock.UtcNow));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
