using System.Globalization;
using Sgt.BuildingBlocks;
using Sgt.Modules.Audit.Application.Ports;
using Sgt.Modules.Audit.Domain;

namespace Sgt.Modules.Audit.Application.Incidents;

public sealed record OpenIncidentCommand(
    TenantId TenantId, Guid IncidentId, string? Title, IncidentCategory Category, IncidentSeverity Severity, string? Location, string? CameraRef,
    string? PlayerNumber, string? Description, DateTimeOffset OccurredAt, AuditContext Audit);

public sealed record AddIncidentNoteCommand(TenantId TenantId, Guid IncidentId, Guid NoteId, string? Text, AuditContext Audit);

public sealed record RequestIncidentCloseCommand(TenantId TenantId, Guid IncidentId, string? Resolution, AuditContext Audit);

public sealed record DecideIncidentCloseCommand(TenantId TenantId, Guid IncidentId, bool Approve, AuditContext Audit);

public sealed record ListIncidentsQuery(TenantId TenantId, IncidentStatus? Status, IncidentCategory? Category, DateTimeOffset? From, DateTimeOffset? To, string? Cursor, int Limit);

public sealed record GetIncidentQuery(TenantId TenantId, Guid IncidentId);

public sealed record IncidentSummaryView(
    Guid Id, string Title, string Category, string Severity, string Location, string Status, DateTimeOffset OccurredAt, DateTimeOffset OpenedAt, Guid OpenedBy);

public sealed record IncidentPage(IReadOnlyList<IncidentSummaryView> Items, string? NextCursor);

public sealed record IncidentNoteView(Guid Id, string Text, Guid ActorId, string Terminal, string ReasonCode, Guid CorrelationId, DateTimeOffset At);

public sealed record IncidentTimelineView(string Kind, string? Text, Guid ActorId, string Terminal, string ReasonCode, Guid CorrelationId, DateTimeOffset At);

/// <summary>Olay raporu (Spec 082 KK4): olay + kanıt notları + zaman çizelgesi. Kişisel veri yok (oyuncu yalnız numarasıyla).</summary>
public sealed record IncidentReportView(
    Guid Id, string Title, string Category, string Severity, string Location, string? CameraRef, string? PlayerNumber, string Description, DateTimeOffset OccurredAt,
    string Status, DateTimeOffset OpenedAt, Guid OpenedBy, string? Resolution, Guid? CloseRequestedBy, Guid? ClosedBy, DateTimeOffset? ClosedAt,
    IReadOnlyList<IncidentNoteView> Notes, IReadOnlyList<IncidentTimelineView> Timeline);

internal static class IncidentSupport
{
    public static string Summary(string what, SurveillanceIncident i)
    {
        var text = $"{what}: {i.Title}";
        return text.Length > 900 ? text[..900] : text;
    }

    public static void Record(IAuditLog log, SurveillanceIncident i, string eventType, AuditContext audit, DateTimeOffset at) =>
        log.Add(AuditEntry.Record(i.TenantId, "Sgt.Modules.Audit.Incident." + eventType, Summary(eventType, i), audit, at));

    public static IncidentReportView Report(SurveillanceIncident i) => new(
        i.Id, i.Title, i.Category.ToString(), i.Severity.ToString(), i.Location, i.CameraRef, i.PlayerNumber, i.Description, i.OccurredAt, i.Status.ToString(),
        i.OpenedAt, i.OpenAudit.Actor.Value, i.Resolution, i.CloseRequestAudit?.Actor.Value,
        i.Status == IncidentStatus.Closed ? i.Close?.DecidedBy?.Value : null, i.Status == IncidentStatus.Closed ? i.Close?.DecidedAt : null,
        i.Notes.OrderBy(n => n.At).ThenBy(n => n.Id).Select(n => new IncidentNoteView(n.Id, n.Text, n.Audit.Actor.Value, n.Audit.Terminal, n.Audit.Reason.Value, n.Audit.CorrelationId, n.At)).ToList(),
        i.Events.OrderBy(e => e.At).Select(e => new IncidentTimelineView(e.Kind, e.Text, e.Audit.Actor.Value, e.Audit.Terminal, e.Audit.Reason.Value, e.Audit.CorrelationId, e.At)).ToList());

    public static string Encode(DateTimeOffset at, Guid id) => $"{at.UtcTicks}.{id}";

    public static (DateTimeOffset? At, Guid? Id, bool Valid) Parse(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return (null, null, true);
        }

        var parts = cursor.Split('.', 2);
        return parts.Length == 2 && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks <= DateTimeOffset.MaxValue.UtcTicks && Guid.TryParse(parts[1], out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id, true)
            : (null, null, false);
    }
}

/// <summary>IncidentId idempotency anahtarıdır: aynı içerik aynı olayı döner, farklı içerik 409.</summary>
public sealed class OpenIncidentHandler(IIncidentRepository incidents, IAuditLog log, IAuditUnitOfWork unitOfWork, IClock clock) : ICommandHandler<OpenIncidentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(OpenIncidentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await incidents.Get(command.TenantId, command.IncidentId, ct);
        if (existing is not null)
        {
            return existing.IsSameOpening(command.Title, command.Category, command.Severity, command.Location, command.CameraRef, command.PlayerNumber, command.Description, command.OccurredAt)
                ? existing.Id
                : IncidentErrors.DuplicateMismatch;
        }

        var at = clock.UtcNow;
        var opened = SurveillanceIncident.Open(
            command.IncidentId, command.TenantId, command.Title, command.Category, command.Severity, command.Location, command.CameraRef, command.PlayerNumber,
            command.Description, command.OccurredAt, command.Audit, at);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        incidents.Add(opened.Value);
        IncidentSupport.Record(log, opened.Value, "Opened", command.Audit, at);
        await unitOfWork.Commit(ct);
        return opened.Value.Id;
    }
}

public sealed class AddIncidentNoteHandler(IIncidentRepository incidents, IAuditLog log, IAuditUnitOfWork unitOfWork, IClock clock) : ICommandHandler<AddIncidentNoteCommand>
{
    public async Task<Result> Handle(AddIncidentNoteCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var incident = await incidents.Get(command.TenantId, command.IncidentId, ct);
        if (incident is null)
        {
            return IncidentErrors.NotFound;
        }

        if (incident.Notes.FirstOrDefault(n => n.Id == command.NoteId) is { } same)
        {
            return same.Text == command.Text?.Trim() ? Result.Success() : IncidentErrors.DuplicateMismatch;
        }

        var at = clock.UtcNow;
        var added = incident.AddNote(command.NoteId, command.Text, command.Audit, at);
        if (added.IsFailure)
        {
            return added.Error;
        }

        incidents.Save(incident);
        IncidentSupport.Record(log, incident, "NoteAdded", command.Audit, at);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class RequestIncidentCloseHandler(IIncidentRepository incidents, IAuditLog log, IAuditUnitOfWork unitOfWork, IClock clock) : ICommandHandler<RequestIncidentCloseCommand>
{
    public async Task<Result> Handle(RequestIncidentCloseCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var incident = await incidents.Get(command.TenantId, command.IncidentId, ct);
        if (incident is null)
        {
            return IncidentErrors.NotFound;
        }

        var at = clock.UtcNow;
        var requested = incident.RequestClose(command.Resolution, command.Audit, at);
        if (requested.IsFailure)
        {
            return requested;
        }

        incidents.Save(incident);
        IncidentSupport.Record(log, incident, "CloseRequested", command.Audit, at);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Onayda isteği yapan kişi karar veremez (dört göz); durum yeniden okunur.</summary>
public sealed class DecideIncidentCloseHandler(IIncidentRepository incidents, IAuditLog log, IAuditUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DecideIncidentCloseCommand>
{
    public async Task<Result> Handle(DecideIncidentCloseCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var incident = await incidents.Get(command.TenantId, command.IncidentId, ct);
        if (incident is null)
        {
            return IncidentErrors.NotFound;
        }

        var at = clock.UtcNow;
        var decided = incident.DecideClose(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        incidents.Save(incident);
        IncidentSupport.Record(log, incident, command.Approve ? "Closed" : "CloseRejected", command.Audit, at);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class ListIncidentsHandler(IIncidentRepository incidents) : IQueryHandler<ListIncidentsQuery, Result<IncidentPage>>
{
    public async Task<Result<IncidentPage>> Handle(ListIncidentsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var cursor = IncidentSupport.Parse(query.Cursor);
        if (!cursor.Valid)
        {
            return IncidentErrors.InvalidPage;
        }

        var limit = Math.Clamp(query.Limit <= 0 ? 50 : query.Limit, 1, 100);
        var rows = await incidents.List(query.TenantId, new IncidentFilter(query.Status, query.Category, query.From, query.To, cursor.At, cursor.Id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new IncidentPage(
            items.Select(i => new IncidentSummaryView(i.Id, i.Title, i.Category.ToString(), i.Severity.ToString(), i.Location, i.Status.ToString(), i.OccurredAt, i.OpenedAt, i.OpenAudit.Actor.Value)).ToList(),
            rows.Count > limit ? IncidentSupport.Encode(items[^1].OpenedAt, items[^1].Id) : null);
    }
}

/// <summary>Olay raporu: olay + kanıt notları + zaman çizelgesi (salt okuma).</summary>
public sealed class GetIncidentReportHandler(IIncidentRepository incidents) : IQueryHandler<GetIncidentQuery, Result<IncidentReportView>>
{
    public async Task<Result<IncidentReportView>> Handle(GetIncidentQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var incident = await incidents.Get(query.TenantId, query.IncidentId, ct);
        return incident is null ? IncidentErrors.NotFound : IncidentSupport.Report(incident);
    }
}
