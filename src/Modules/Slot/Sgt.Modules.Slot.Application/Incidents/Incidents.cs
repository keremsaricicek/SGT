using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Incidents;

public sealed record OpenIncidentCommand(
    TenantId TenantId, string AssetNumber, IncidentKind Kind, string Description, string Reference, AuditContext Audit);

/// <summary>Arıza/bakım kaydı açar. Aynı referans aynı içerikle tekrar gelirse mevcut kaydın kimliği döner.</summary>
public sealed class OpenIncidentHandler(ISlotMachineRepository machines, IIncidentRepository incidents, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<OpenIncidentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(OpenIncidentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var machine = await machines.GetByAsset(command.TenantId, command.AssetNumber ?? string.Empty, ct);
        if (machine is null)
        {
            return SlotErrors.MachineNotFound;
        }

        var incident = MachineIncident.Open(
            command.TenantId, machine.Id, command.Kind, command.Description, command.Reference, command.Audit, clock.UtcNow);
        if (incident.IsFailure)
        {
            return incident.Error;
        }

        if (await incidents.FindByReference(command.TenantId, incident.Value.Reference, ct) is { } existing)
        {
            return existing.MachineId == machine.Id && existing.Kind == command.Kind && existing.Description == incident.Value.Description
                ? existing.Id
                : SlotErrors.DuplicateRequestMismatch;
        }

        incidents.Add(incident.Value);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "IncidentOpened", $"{machine.AssetNumber} {command.Kind}", clock.UtcNow));
        await unitOfWork.Commit(ct);
        return incident.Value.Id;
    }
}

public sealed record CloseIncidentCommand(TenantId TenantId, Guid IncidentId, string Resolution, AuditContext Audit);

public sealed class CloseIncidentHandler(IIncidentRepository incidents, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CloseIncidentCommand>
{
    public async Task<Result> Handle(CloseIncidentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var incident = await incidents.Get(command.TenantId, command.IncidentId, ct);
        if (incident is null)
        {
            return SlotErrors.IncidentNotFound;
        }

        var closed = incident.Close(command.Resolution, command.Audit, clock.UtcNow);
        if (closed.IsFailure)
        {
            return closed;
        }

        incidents.Update(incident);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "IncidentClosed", incident.Id.ToString(), clock.UtcNow));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListIncidentsQuery(TenantId TenantId, Guid? MachineId, bool OpenOnly, int Take = 100);

public sealed record IncidentView(
    Guid IncidentId, Guid MachineId, string Kind, string Description, DateTimeOffset OpenedAt, DateTimeOffset? ClosedAt, string? Resolution);

public sealed class ListIncidentsHandler(IIncidentRepository incidents) : IQueryHandler<ListIncidentsQuery, IReadOnlyList<IncidentView>>
{
    public async Task<IReadOnlyList<IncidentView>> Handle(ListIncidentsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var list = await incidents.List(query.TenantId, query.MachineId, query.OpenOnly, Math.Clamp(query.Take, 1, 200), ct);
        return list.Select(i => new IncidentView(i.Id, i.MachineId, i.Kind.ToString(), i.Description, i.OpenedAt, i.ClosedAt, i.Resolution)).ToList();
    }
}
