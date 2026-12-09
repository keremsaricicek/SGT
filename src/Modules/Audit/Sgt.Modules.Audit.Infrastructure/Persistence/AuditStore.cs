using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Audit.Application.Ports;
using Sgt.Modules.Audit.Application.Search;
using Sgt.Modules.Audit.Domain;

namespace Sgt.Modules.Audit.Infrastructure.Persistence;

internal sealed class AuditLog(AuditDbContext db) : IAuditLog
{
    public void Add(AuditEntry entry) => db.Entries.Add(new AuditEntryRow
    {
        Id = entry.Id,
        TenantId = entry.TenantId.Value,
        EventType = entry.EventType,
        Summary = entry.Summary.Length > 1000 ? entry.Summary[..1000] : entry.Summary,
        ActorId = entry.Audit.Actor.Value,
        Terminal = entry.Audit.Terminal,
        ReasonCode = entry.Audit.Reason.Value,
        CorrelationId = entry.Audit.CorrelationId,
        OccurredAt = entry.OccurredAt,
        RecordedAt = entry.RecordedAt,
    });
}

internal sealed class AuditSearch(AuditDbContext db) : IAuditSearch
{
    public async Task<IReadOnlyList<AuditEntryView>> Search(SearchAuditEntriesQuery query, CancellationToken ct)
    {
        var entries = db.Entries.AsNoTracking().Where(e => e.TenantId == query.TenantId.Value);
        if (query.From is { } from)
        {
            entries = entries.Where(e => e.OccurredAt >= from);
        }

        if (query.To is { } to)
        {
            entries = entries.Where(e => e.OccurredAt < to);
        }

        if (query.Actor is { } actor)
        {
            entries = entries.Where(e => e.ActorId == actor.Value);
        }

        if (query.CorrelationId is { } correlationId)
        {
            entries = entries.Where(e => e.CorrelationId == correlationId);
        }

        return await entries
            .OrderByDescending(e => e.OccurredAt)
            .Take(query.Take)
            .Select(e => new AuditEntryView(e.Id, e.EventType, e.Summary, e.ActorId, e.Terminal, e.ReasonCode, e.CorrelationId, e.OccurredAt))
            .ToListAsync(ct);
    }
}

internal sealed class TrackedIncidents
{
    public Dictionary<Guid, (IncidentRow Row, HashSet<Guid> Notes, HashSet<Guid> Events)> Loaded { get; } = [];
}

internal sealed class IncidentRepository(AuditDbContext db, TrackedIncidents tracked) : IIncidentRepository
{
    public async Task<SurveillanceIncident?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Incidents.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        var notes = await db.IncidentNotes.AsNoTracking().Where(n => n.TenantId == tenantId.Value && n.IncidentId == id).OrderBy(n => n.At).ThenBy(n => n.Id).ToListAsync(ct);
        var events = await db.IncidentEvents.AsNoTracking().Where(e => e.TenantId == tenantId.Value && e.IncidentId == id).OrderBy(e => e.At).ThenBy(e => e.Id).ToListAsync(ct);
        tracked.Loaded[id] = (row, notes.Select(n => n.Id).ToHashSet(), events.Select(e => e.Id).ToHashSet());
        return ToDomain(row, notes, events);
    }

    public void Add(SurveillanceIncident incident)
    {
        var row = new IncidentRow
        {
            TenantId = incident.TenantId.Value, Id = incident.Id, Title = incident.Title, Category = incident.Category.ToString(), Severity = incident.Severity.ToString(),
            Location = incident.Location, CameraRef = incident.CameraRef, PlayerNumber = incident.PlayerNumber, Description = incident.Description, OccurredAt = incident.OccurredAt,
            Status = incident.Status.ToString(), OpenedBy = incident.OpenAudit.Actor.Value, OpenTerminal = incident.OpenAudit.Terminal, OpenReasonCode = incident.OpenAudit.Reason.Value,
            OpenCorrelationId = incident.OpenAudit.CorrelationId, OpenedAt = incident.OpenedAt,
        };
        db.Incidents.Add(row);
        foreach (var e in incident.Events)
        {
            db.IncidentEvents.Add(EventRow(incident, e));
        }
    }

    public void Save(SurveillanceIncident incident)
    {
        var (row, notes, events) = tracked.Loaded[incident.Id];
        row.Status = incident.Status.ToString();
        row.Resolution = incident.Resolution;
        row.CloseStatus = incident.Close?.Status.ToString();
        row.CloseRequestedBy = incident.CloseRequestAudit?.Actor.Value;
        row.CloseRequestedAt = incident.Close is null ? null : row.CloseRequestedAt;
        row.CloseRequestTerminal = incident.CloseRequestAudit?.Terminal;
        row.CloseRequestReasonCode = incident.CloseRequestAudit?.Reason.Value;
        row.CloseRequestCorrelationId = incident.CloseRequestAudit?.CorrelationId;
        row.CloseDecidedBy = incident.Close?.DecidedBy?.Value;
        row.CloseDecidedAt = incident.Close?.DecidedAt;
        row.CloseDecisionTerminal = incident.CloseDecisionAudit?.Terminal;
        row.CloseDecisionReasonCode = incident.CloseDecisionAudit?.Reason.Value;
        row.CloseDecisionCorrelationId = incident.CloseDecisionAudit?.CorrelationId;
        row.Touch++;
        foreach (var n in incident.Notes.Where(n => !notes.Contains(n.Id)))
        {
            db.IncidentNotes.Add(new IncidentNoteRow
            {
                TenantId = incident.TenantId.Value, Id = n.Id, IncidentId = incident.Id, Text = n.Text, ActorId = n.Audit.Actor.Value, Terminal = n.Audit.Terminal,
                ReasonCode = n.Audit.Reason.Value, CorrelationId = n.Audit.CorrelationId, At = n.At,
            });
        }

        foreach (var e in incident.Events.Where(e => !events.Contains(e.Id)))
        {
            db.IncidentEvents.Add(EventRow(incident, e));
            if (e.Kind == "CloseRequested")
            {
                row.CloseRequestedAt = e.At;
            }
        }
    }

    public async Task<IReadOnlyList<SurveillanceIncident>> List(TenantId tenantId, IncidentFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.Incidents.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (filter.Category is { } category)
        {
            var name = category.ToString();
            query = query.Where(r => r.Category == name);
        }

        if (filter.From is { } from)
        {
            query = query.Where(r => r.OccurredAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(r => r.OccurredAt < to);
        }

        if (filter.BeforeAt is { } at && filter.BeforeId is { } id)
        {
            query = query.Where(r => r.OpenedAt < at || (r.OpenedAt == at && r.Id.CompareTo(id) < 0));
        }

        var rows = await query.OrderByDescending(r => r.OpenedAt).ThenByDescending(r => r.Id).Take(filter.Take).ToListAsync(ct);
        return rows.Select(r => ToDomain(r, [], [])).ToList();
    }

    private static IncidentEventRow EventRow(SurveillanceIncident incident, IncidentEvent e) => new()
    {
        TenantId = incident.TenantId.Value, Id = e.Id, IncidentId = incident.Id, Kind = e.Kind, Text = e.Text, ActorId = e.Audit.Actor.Value, Terminal = e.Audit.Terminal,
        ReasonCode = e.Audit.Reason.Value, CorrelationId = e.Audit.CorrelationId, At = e.At,
    };

    private static AuditContext Ctx(Guid actor, string terminal, string reason, Guid correlation) => new(new UserId(actor), terminal, ReasonCode.Of(reason), correlation);

    private static SurveillanceIncident ToDomain(IncidentRow r, IReadOnlyList<IncidentNoteRow> notes, IReadOnlyList<IncidentEventRow> events)
    {
        FourEyesDecision? close = r.CloseStatus is null || r.CloseRequestedBy is null
            ? null
            : FourEyesDecision.Restore(new UserId(r.CloseRequestedBy.Value), Enum.Parse<DecisionStatus>(r.CloseStatus), r.CloseDecidedBy is { } d ? new UserId(d) : null, r.CloseDecidedAt);
        AuditContext? requestAudit = r.CloseRequestedBy is { } rb ? Ctx(rb, r.CloseRequestTerminal ?? string.Empty, r.CloseRequestReasonCode ?? "UNKNOWN", r.CloseRequestCorrelationId ?? Guid.Empty) : null;
        AuditContext? decisionAudit = r.CloseDecidedBy is { } db2 ? Ctx(db2, r.CloseDecisionTerminal ?? string.Empty, r.CloseDecisionReasonCode ?? "UNKNOWN", r.CloseDecisionCorrelationId ?? Guid.Empty) : null;
        return SurveillanceIncident.Restore(
            r.Id, new TenantId(r.TenantId), r.Title, Enum.Parse<IncidentCategory>(r.Category), Enum.Parse<IncidentSeverity>(r.Severity), r.Location, r.CameraRef, r.PlayerNumber,
            r.Description, r.OccurredAt, Enum.Parse<IncidentStatus>(r.Status), Ctx(r.OpenedBy, r.OpenTerminal, r.OpenReasonCode, r.OpenCorrelationId), r.OpenedAt, r.Resolution,
            close, requestAudit, decisionAudit,
            notes.Select(n => new IncidentNote(n.Id, n.Text, Ctx(n.ActorId, n.Terminal, n.ReasonCode, n.CorrelationId), n.At)).ToList(),
            events.Select(e => new IncidentEvent(e.Id, e.Kind, e.Text, Ctx(e.ActorId, e.Terminal, e.ReasonCode, e.CorrelationId), e.At)).ToList());
    }
}

internal sealed class AuditInbox(AuditDbContext db, IClock clock) : EfInbox<AuditDbContext>(db, clock), IAuditInbox;

internal sealed class AuditUnitOfWork(AuditDbContext db) : IAuditUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Olay aynı anda başka bir kullanıcı tarafından değiştirildi; tekrar deneyin.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı kayıt aynı anda başka bir istekle eklendi.", e);
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<AuditDbContext>
{
    public AuditDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AuditDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", AuditDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
