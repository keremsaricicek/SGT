using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Infrastructure.Persistence;

/// <summary>Oturum deposu. Mesaj içeriği kişisel veri olarak şifreli saklanır; oturumu yalnız sahibi okur ve siler.</summary>
internal sealed class SessionRepository(AssistantDbContext db, IPersonalDataProtector protector) : IAssistantSessionRepository
{
    private readonly Dictionary<Guid, SessionRow> _tracked = [];

    public async Task<AssistantSession?> Get(TenantId tenantId, UserId userId, Guid sessionId, CancellationToken ct)
    {
        var row = await db.Sessions.SingleOrDefaultAsync(s => s.TenantId == tenantId.Value && s.Id == sessionId && s.UserId == userId.Value, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        var messages = await db.Messages.AsNoTracking()
            .Where(m => m.TenantId == row.TenantId && m.SessionId == row.Id)
            .OrderBy(m => m.Seq)
            .Take(AssistantSession.MaxMessages)
            .ToListAsync(ct);
        return AssistantSession.Restore(
            row.Id, tenantId, userId, row.StartedAt, row.LastActivityAt,
            messages.Select(m => new ChatMessage(Enum.Parse<ChatRole>(m.Role), protector.Unprotect(m.ContentEncrypted), m.At)));
    }

    public void Add(AssistantSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        db.Sessions.Add(new SessionRow
        {
            TenantId = session.TenantId.Value, Id = session.Id, UserId = session.UserId.Value, StartedAt = session.StartedAt, LastActivityAt = session.LastActivityAt,
        });
        AddMessages(session, 0);
    }

    public void SaveNewMessages(AssistantSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var row = _tracked[session.Id];
        row.LastActivityAt = session.LastActivityAt;
        AddMessages(session, session.Messages.Count - session.NewMessages.Count);
    }

    public async Task<IReadOnlyList<SessionSummary>> List(TenantId tenantId, UserId userId, int take, CancellationToken ct)
    {
        var rows = await db.Sessions.AsNoTracking()
            .Where(s => s.TenantId == tenantId.Value && s.UserId == userId.Value)
            .OrderByDescending(s => s.LastActivityAt)
            .Take(take)
            .Select(s => new
            {
                s.Id, s.StartedAt, s.LastActivityAt,
                Count = db.Messages.Count(m => m.TenantId == s.TenantId && m.SessionId == s.Id && m.Role != nameof(ChatRole.Tool)),
            })
            .ToListAsync(ct);
        return rows.Select(r => new SessionSummary(r.Id, r.StartedAt, r.LastActivityAt, r.Count)).ToList();
    }

    public async Task<bool> Delete(TenantId tenantId, UserId userId, Guid sessionId, CancellationToken ct) =>
        await db.Sessions.Where(s => s.TenantId == tenantId.Value && s.Id == sessionId && s.UserId == userId.Value).ExecuteDeleteAsync(ct) > 0;

    public async Task<int> PurgeInactiveBefore(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct)
    {
        var ids = await db.Sessions.AsNoTracking()
            .Where(s => s.TenantId == tenantId.Value && s.LastActivityAt < cutoff)
            .OrderBy(s => s.LastActivityAt)
            .Select(s => s.Id)
            .Take(batch)
            .ToListAsync(ct);
        return ids.Count == 0 ? 0 : await db.Sessions.Where(s => s.TenantId == tenantId.Value && ids.Contains(s.Id)).ExecuteDeleteAsync(ct);
    }

    private void AddMessages(AssistantSession session, int firstSeq)
    {
        var seq = firstSeq;
        foreach (var m in session.NewMessages)
        {
            db.Messages.Add(new MessageRow
            {
                TenantId = session.TenantId.Value, SessionId = session.Id, Seq = seq++, Role = m.Role.ToString(), ContentEncrypted = protector.Protect(m.Content), At = m.At,
            });
        }
    }
}

internal sealed class ToolCallLog(AssistantDbContext db) : IToolCallLog
{
    public void Add(ToolCallRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        db.ToolCalls.Add(new ToolCallRow
        {
            TenantId = record.TenantId.Value, Id = record.Id, SessionId = record.SessionId, UserId = record.Audit.Actor.Value, Terminal = record.Audit.Terminal,
            ReasonCode = record.Audit.Reason.Value, CorrelationId = record.Audit.CorrelationId, Tool = record.Tool, Outcome = record.Outcome,
            ArgumentsDigest = record.ArgumentsDigest, At = record.At,
        });
    }
}

internal sealed class ProposalRepository(AssistantDbContext db, IPersonalDataProtector protector) : IProposalRepository
{
    private readonly Dictionary<Guid, ProposalRow> _tracked = [];

    public async Task<ActionProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct)
    {
        var row = await db.Proposals.SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == proposalId, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        var parameters = JsonSerializer.Deserialize<Dictionary<string, string>>(protector.Unprotect(row.ParametersEncrypted)) ?? [];
        return ActionProposal.Restore(
            row.Id, tenantId, row.SessionId, row.Kind, parameters, new UserId(row.Proposer), row.CreatedAt, row.ExpiresAt,
            Enum.Parse<ProposalStatus>(row.Status), row.ResolvedAt, row.FailureCode);
    }

    public void Add(ActionProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        db.Proposals.Add(new ProposalRow
        {
            TenantId = proposal.TenantId.Value, Id = proposal.Id, SessionId = proposal.SessionId, Kind = proposal.Kind,
            ParametersEncrypted = protector.Protect(JsonSerializer.Serialize(proposal.Parameters)), Proposer = proposal.Proposer.Value,
            CreatedAt = proposal.CreatedAt, ExpiresAt = proposal.ExpiresAt, Status = proposal.Status.ToString(),
        });
    }

    public void SaveResolution(ActionProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        var row = _tracked[proposal.Id];
        row.Status = proposal.Status.ToString();
        row.ResolvedAt = proposal.ResolvedAt;
        row.FailureCode = proposal.FailureCode;
    }

    public async Task<int> PurgeBefore(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct)
    {
        var ids = await db.Proposals.AsNoTracking()
            .Where(p => p.TenantId == tenantId.Value && p.CreatedAt < cutoff)
            .OrderBy(p => p.CreatedAt)
            .Select(p => p.Id)
            .Take(batch)
            .ToListAsync(ct);
        return ids.Count == 0 ? 0 : await db.Proposals.Where(p => p.TenantId == tenantId.Value && ids.Contains(p.Id)).ExecuteDeleteAsync(ct);
    }
}

internal sealed class StayRequestRepository(AssistantDbContext db) : IStayRequestRepository
{
    private readonly Dictionary<Guid, StayRequestRow> _tracked = [];

    public async Task<StayRequest?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.StayRequests.SingleOrDefaultAsync(s => s.TenantId == tenantId.Value && s.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return StayRequest.Restore(
            row.Id, tenantId, row.PlayerId, row.CheckIn, row.CheckOut, row.Guests, row.Note,
            new AuditContext(new UserId(row.RequestedBy), row.RequestTerminal, ReasonCode.Of(row.RequestReasonCode), row.RequestCorrelationId), row.RequestedAt, row.ViaAssistant,
            FourEyesDecision.Restore(new UserId(row.RequestedBy), Enum.Parse<DecisionStatus>(row.Status), row.DecidedBy is { } by ? new UserId(by) : null, row.DecidedAt),
            row.DecidedBy is { } who && row.DecisionTerminal is { } terminal && row.DecisionReasonCode is { } reason && row.DecisionCorrelationId is { } correlation
                ? new AuditContext(new UserId(who), terminal, ReasonCode.Of(reason), correlation)
                : null);
    }

    public void Add(StayRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var row = new StayRequestRow
        {
            TenantId = request.TenantId.Value, Id = request.Id, PlayerId = request.PlayerId, CheckIn = request.CheckIn, CheckOut = request.CheckOut, Guests = request.Guests,
            Note = request.Note, ViaAssistant = request.ViaAssistant, RequestedBy = request.RequestAudit.Actor.Value, RequestTerminal = request.RequestAudit.Terminal,
            RequestReasonCode = request.RequestAudit.Reason.Value, RequestCorrelationId = request.RequestAudit.CorrelationId, RequestedAt = request.RequestedAt,
        };
        CopyDecision(request, row);
        db.StayRequests.Add(row);
    }

    public void SaveDecision(StayRequest request, WorkItem? createdWorkItem)
    {
        ArgumentNullException.ThrowIfNull(request);
        CopyDecision(request, _tracked[request.Id]);
        if (createdWorkItem is not null)
        {
            db.WorkItems.Add(new WorkItemRow
            {
                TenantId = createdWorkItem.TenantId.Value, Id = createdWorkItem.Id, Kind = createdWorkItem.Kind, SourceId = createdWorkItem.SourceId,
                PlayerId = createdWorkItem.PlayerId, CheckIn = createdWorkItem.CheckIn, CheckOut = createdWorkItem.CheckOut, CreatedAt = createdWorkItem.CreatedAt,
                Status = createdWorkItem.Status.ToString(),
            });
        }
    }

    public async Task<IReadOnlyList<StayRequestView>> List(TenantId tenantId, StayRequestFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.StayRequests.AsNoTracking().Where(s => s.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(s => s.Status == name);
        }

        if (filter.BeforeRequestedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(s => s.RequestedAt < at || (s.RequestedAt == at && s.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(s => s.RequestedAt).ThenByDescending(s => s.Id).Take(filter.Take).ToListAsync(ct);
        return rows.Select(s => new StayRequestView(
            s.Id, s.PlayerId, s.CheckIn, s.CheckOut, s.Guests, s.Note, s.Status, s.RequestedAt, s.RequestedBy, s.ViaAssistant, s.DecidedBy, s.DecidedAt)).ToList();
    }

    private static void CopyDecision(StayRequest r, StayRequestRow row)
    {
        row.Status = r.Decision.Status.ToString();
        row.DecidedBy = r.Decision.DecidedBy?.Value;
        row.DecidedAt = r.Decision.DecidedAt;
        row.DecisionTerminal = r.DecisionAudit?.Terminal;
        row.DecisionReasonCode = r.DecisionAudit?.Reason.Value;
        row.DecisionCorrelationId = r.DecisionAudit?.CorrelationId;
    }
}

internal sealed class WorkItemRepository(AssistantDbContext db) : IWorkItemRepository
{
    private readonly Dictionary<Guid, WorkItemRow> _tracked = [];

    public async Task<WorkItem?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.WorkItems.SingleOrDefaultAsync(w => w.TenantId == tenantId.Value && w.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return WorkItem.Restore(
            row.Id, tenantId, row.Kind, row.SourceId, row.PlayerId, row.CheckIn, row.CheckOut, row.CreatedAt, Enum.Parse<WorkItemStatus>(row.Status),
            row.CompletedBy is { } by ? new UserId(by) : null, row.CompletedAt);
    }

    public void SaveCompletion(WorkItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var row = _tracked[item.Id];
        row.Status = item.Status.ToString();
        row.CompletedBy = item.CompletedBy?.Value;
        row.CompletedAt = item.CompletedAt;
    }

    public async Task<IReadOnlyList<WorkItemView>> List(TenantId tenantId, WorkItemFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.WorkItems.AsNoTracking().Where(w => w.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(w => w.Status == name);
        }

        if (filter.BeforeCreatedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(w => w.CreatedAt < at || (w.CreatedAt == at && w.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id).Take(filter.Take).ToListAsync(ct);
        return rows.Select(w => new WorkItemView(w.Id, w.Kind, w.SourceId, w.PlayerId, w.CheckIn, w.CheckOut, w.Status, w.CreatedAt, w.CompletedAt)).ToList();
    }
}

internal sealed class AssistantOutbox(AssistantDbContext db, IntegrationEventSerializer serializer) : IAssistantOutbox
{
    public void Add(IIntegrationEvent integrationEvent) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(integrationEvent));
}

internal sealed class AssistantUnitOfWork(AssistantDbContext db) : IAssistantUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Kayıt başka bir kullanıcı veya istek tarafından değiştirildi.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı kayıt aynı anda başka bir istekle eklendi.", e);
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<AssistantDbContext>
{
    public AssistantDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AssistantDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", AssistantDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}

/// <summary>
/// Saklama maskeleme (Spec 054 KK3). Tek SQL ifadesi, kimlik kümesiyle sınırlı parti; maskelenmiş satırlar (masked_at dolu) bir daha seçilmez.
/// UPDATE yalnız bu alanlara tetikleyiciyle açıktır; satır silinmez.
/// </summary>
internal sealed class RetentionMasker(AssistantDbContext db, IClock clock) : IRetentionMasker
{
    public const string MaskedNote = "[anonim]";

    public Task<int> MaskStayNotes(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($@"
UPDATE assistant.stay_requests SET note = {MaskedNote}, note_masked_at = {clock.UtcNow}
WHERE (tenant_id, id) IN (
    SELECT tenant_id, id FROM assistant.stay_requests
    WHERE tenant_id = {tenantId.Value} AND status <> 'Pending' AND note_masked_at IS NULL AND decided_at < {cutoff}
    ORDER BY decided_at, id LIMIT {batch})", ct);

    public Task<int> MaskToolCallArguments(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($@"
UPDATE assistant.tool_calls SET arguments_digest = repeat('0', 64), arguments_masked_at = {clock.UtcNow}
WHERE (tenant_id, id) IN (
    SELECT tenant_id, id FROM assistant.tool_calls
    WHERE tenant_id = {tenantId.Value} AND arguments_masked_at IS NULL AND at < {cutoff}
    ORDER BY at, id LIMIT {batch})", ct);
}
