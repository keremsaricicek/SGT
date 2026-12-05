using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class FacilitySettingRepository(FinanceDbContext db, TrackedShifts tracked) : IFacilitySettingRepository
{
    public async Task<FacilitySettingProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct)
    {
        var row = await db.SettingProposals.SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == proposalId, ct);
        if (row is null)
        {
            return null;
        }

        var proposal = SettingsMapping.ToDomain(row);
        tracked.SettingProposals[proposal] = row;
        return proposal;
    }

    public void Add(FacilitySettingProposal proposal) => tracked.SettingProposals[proposal] = null;
}

internal static class SettingsMapping
{
    public static FacilitySettingProposal ToDomain(FacilitySettingProposalRow r) =>
        FacilitySettingProposal.Restore(
            r.Id, new TenantId(r.TenantId), Enum.Parse<FacilityPolicyScope>(r.Scope), r.Document, r.BaseVersion, r.Note,
            new AuditContext(new UserId(r.RequestedBy), r.RequestTerminal, ReasonCode.Of(r.RequestReasonCode), r.RequestCorrelationId), r.RequestedAt,
            FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
            r.DecidedBy is { } who && r.DecisionTerminal is { } terminal && r.DecisionReasonCode is { } reason && r.DecisionCorrelationId is { } correlation
                ? new AuditContext(new UserId(who), terminal, ReasonCode.Of(reason), correlation)
                : null,
            r.ResultVersion);

    /// <summary>İstek alanları yalnız ilk yazımda; sonrasında yalnız karar alanları (tetikleyici de zorlar).</summary>
    public static void CopyTo(FacilitySettingProposal p, FacilitySettingProposalRow row)
    {
        row.TenantId = p.TenantId.Value;
        row.Id = p.Id;
        row.Scope = p.Scope.ToString();
        row.Document = p.Document;
        row.BaseVersion = p.BaseVersion;
        row.Note = p.Note;
        row.RequestedBy = p.RequestAudit.Actor.Value;
        row.RequestTerminal = p.RequestAudit.Terminal;
        row.RequestReasonCode = p.RequestAudit.Reason.Value;
        row.RequestCorrelationId = p.RequestAudit.CorrelationId;
        row.RequestedAt = p.RequestedAt;
        row.Status = p.Decision.Status.ToString();
        row.DecidedBy = p.Decision.DecidedBy?.Value;
        row.DecidedAt = p.Decision.DecidedAt;
        row.DecisionTerminal = p.DecisionAudit?.Terminal;
        row.DecisionReasonCode = p.DecisionAudit?.Reason.Value;
        row.DecisionCorrelationId = p.DecisionAudit?.CorrelationId;
        row.ResultVersion = p.ResultVersion;
    }

    public static FacilitySettingVersionRow ToVersion(FacilitySettingProposal p, SettingChange approved) => new()
    {
        TenantId = p.TenantId.Value, Scope = p.Scope.ToString(), Version = approved.ResultVersion!.Value, Document = p.Document, ProposalId = p.Id,
        ApprovedBy = approved.Audit.Actor.Value, ApprovedAt = approved.OccurredAt,
    };

    public static FacilitySettingChangedV1 ToEvent(FacilitySettingProposal p, SettingChange c) => new(
        c.Id, c.Audit.CorrelationId, c.OccurredAt, p.TenantId, c.Audit, p.Id, p.Scope.ToString(), c.Kind.ToString(), p.BaseVersion, c.ResultVersion, p.Document);
}

/// <summary>
/// Politika sağlayıcıların ortak okuması: kapsamın en son onaylı sürümü; ayar yoksa sabit güvenli varsayılan.
/// Saklı belge çözülemezse (olmamalı: yazarken doğrulanır) kapalı başarısız olur, sessizce gevşetmez.
/// </summary>
internal sealed class StoredPolicies(FinanceDbContext db)
{
    public async Task<T> Get<T>(TenantId tenantId, FacilityPolicyScope scope, T fallback, CancellationToken ct)
        where T : class
    {
        var name = scope.ToString();
        var document = await db.SettingVersions.AsNoTracking()
            .Where(v => v.TenantId == tenantId.Value && v.Scope == name)
            .OrderByDescending(v => v.Version)
            .Select(v => v.Document)
            .FirstOrDefaultAsync(ct);
        return document is null
            ? fallback
            : PolicyJson.Parse<T>(document) ?? throw new InvalidOperationException($"Tesis ayarı {name} çözülemedi.");
    }
}

internal sealed class StoredVaultPolicyProvider(StoredPolicies stored) : IVaultPolicyProvider
{
    public Task<VaultPolicy> Get(TenantId tenantId, CancellationToken ct) => stored.Get(tenantId, FacilityPolicyScope.Vault, VaultPolicy.Default, ct);
}

internal sealed class StoredPlayerAccountPolicyProvider(StoredPolicies stored) : IPlayerAccountPolicyProvider
{
    public Task<PlayerAccountPolicy> Get(TenantId tenantId, CancellationToken ct) => stored.Get(tenantId, FacilityPolicyScope.PlayerAccount, PlayerAccountPolicy.Default, ct);
}

internal sealed class StoredMarkerPolicyProvider(StoredPolicies stored) : IMarkerPolicyProvider
{
    public Task<MarkerPolicy> Get(TenantId tenantId, CancellationToken ct) => stored.Get(tenantId, FacilityPolicyScope.Marker, MarkerPolicy.Default, ct);
}

internal sealed class StoredCryptoPolicyProvider(StoredPolicies stored) : ICryptoPolicyProvider
{
    public Task<CryptoPolicy> Get(TenantId tenantId, CancellationToken ct) => stored.Get(tenantId, FacilityPolicyScope.Crypto, CryptoPolicy.Default, ct);
}

internal sealed class StoredCompPayoutPolicyProvider(StoredPolicies stored) : ICompPayoutPolicyProvider
{
    public Task<CompPayoutPolicy> Get(TenantId tenantId, CancellationToken ct) => stored.Get(tenantId, FacilityPolicyScope.CompPayout, CompPayoutPolicy.Default, ct);
}

internal sealed class FacilitySettingQuery(FinanceDbContext db) : IFacilitySettingQuery
{
    public async Task<int> CurrentVersion(TenantId tenantId, FacilityPolicyScope scope, CancellationToken ct)
    {
        var name = scope.ToString();
        return await db.SettingVersions.AsNoTracking().Where(v => v.TenantId == tenantId.Value && v.Scope == name).MaxAsync(v => (int?)v.Version, ct) ?? 0;
    }

    public async Task<IReadOnlyList<SettingVersionRecord>> Current(TenantId tenantId, CancellationToken ct)
    {
        var rows = await db.SettingVersions.AsNoTracking()
            .Where(v => v.TenantId == tenantId.Value && !db.SettingVersions.Any(n => n.TenantId == v.TenantId && n.Scope == v.Scope && n.Version > v.Version))
            .ToListAsync(ct);
        return rows.Select(v => new SettingVersionRecord(Enum.Parse<FacilityPolicyScope>(v.Scope), v.Version, v.Document, v.ApprovedAt, v.ApprovedBy)).ToList();
    }

    public async Task<IReadOnlyList<SettingProposalView>> ListProposals(TenantId tenantId, SettingProposalFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.SettingProposals.AsNoTracking().Where(p => p.TenantId == tenantId.Value);
        if (filter.Scope is { } scope)
        {
            var name = scope.ToString();
            query = query.Where(p => p.Scope == name);
        }

        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(p => p.Status == name);
        }

        if (filter.BeforeRequestedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(p => p.RequestedAt < at || (p.RequestedAt == at && p.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(p => p.RequestedAt).ThenByDescending(p => p.Id).Take(filter.Take).ToListAsync(ct);
        return rows.Select(p => new SettingProposalView(
            p.Id, p.Scope, p.Document, p.BaseVersion, p.Note, p.Status, p.RequestedAt, p.RequestedBy, p.DecidedBy, p.DecidedAt, p.ResultVersion)).ToList();
    }
}

internal sealed class RejectedHandRepository(FinanceDbContext db, Sgt.BuildingBlocks.Infrastructure.Messaging.IntegrationEventSerializer serializer) : IRejectedHandRepository
{
    public Task<bool> Exists(TenantId tenantId, Guid requestId, CancellationToken ct) =>
        db.RejectedHands.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.RequestId == requestId, ct);

    public async Task<RejectedHandResult?> Get(TenantId tenantId, Guid requestId, CancellationToken ct)
    {
        var r = await db.RejectedHands.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.RequestId == requestId, ct);
        return r is null ? null : ToDomain(r);
    }

    public void Add(RejectedHandResult r)
    {
        db.RejectedHands.Add(new RejectedHandRow
        {
            TenantId = r.TenantId.Value, RequestId = r.RequestId, PlayerId = r.PlayerId, TableCode = r.TableCode, Currency = r.Currency, ChipDelta = r.ChipDelta,
            ErrorCode = r.ErrorCode, ActorId = r.Audit.Actor.Value, Terminal = r.Audit.Terminal, ReasonCode = r.Audit.Reason.Value, CorrelationId = r.Audit.CorrelationId,
            OccurredAt = r.OccurredAt, RejectedAt = r.RejectedAt, Status = r.Status.ToString(), Bet = r.Bet is > 0m ? r.Bet : null, Kind = r.Kind,
        });
        db.Set<Sgt.BuildingBlocks.Infrastructure.Messaging.OutboxMessage>().Add(serializer.ToOutbox(new HandResultRejectedV1(
            Guid.NewGuid(), r.Audit.CorrelationId, r.RejectedAt, r.TenantId, r.Audit, r.RequestId, r.PlayerId, r.TableCode, r.Currency, r.ChipDelta, r.ErrorCode,
            r.Status.ToString(), r.Kind)));
    }

    public async Task Resolve(RejectedHandResult original, RejectedHandStatus status, string? errorCode, AuditContext audit, DateTimeOffset at, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(audit);
        var row = await db.RejectedHands.SingleOrDefaultAsync(r => r.TenantId == original.TenantId.Value && r.RequestId == original.RequestId, ct);
        if (row is null || row.Status != nameof(RejectedHandStatus.Retryable))
        {
            return; // eşzamanlı yeniden uygulama zaten karara bağladı
        }

        row.Status = status.ToString();
        row.ErrorCode = errorCode ?? row.ErrorCode;
        row.ResolvedBy = audit.Actor.Value;
        row.ResolvedAt = at;
        row.ResolvedTerminal = audit.Terminal;
        row.ResolvedReasonCode = audit.Reason.Value;
        row.ResolvedCorrelationId = audit.CorrelationId;
        db.Set<Sgt.BuildingBlocks.Infrastructure.Messaging.OutboxMessage>().Add(serializer.ToOutbox(new HandResultReappliedV1(
            Guid.NewGuid(), audit.CorrelationId, at, original.TenantId, audit, original.RequestId, original.PlayerId, status.ToString(),
            status == RejectedHandStatus.Rejected ? row.ErrorCode : null)));
    }

    internal static RejectedHandResult ToDomain(RejectedHandRow r) => new(
        new TenantId(r.TenantId), r.RequestId, r.PlayerId, r.TableCode, r.Currency, r.ChipDelta, r.ErrorCode,
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.OccurredAt, r.RejectedAt,
        Enum.Parse<RejectedHandStatus>(r.Status), r.Bet, null, null, r.Kind);
}

internal sealed class RejectedHandQuery(FinanceDbContext db) : IRejectedHandQuery
{
    public async Task<IReadOnlyList<RejectedHandView>> List(TenantId tenantId, RejectedHandFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.RejectedHands.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (filter.BeforeRejectedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(r => r.RejectedAt < at || (r.RejectedAt == at && r.RequestId.CompareTo(beforeId) < 0));
        }

        return await query.OrderByDescending(r => r.RejectedAt).ThenByDescending(r => r.RequestId).Take(filter.Take)
            .Select(r => new RejectedHandView(
                r.RequestId, r.PlayerId, r.TableCode, r.Currency, r.ChipDelta, r.ErrorCode, r.Status, r.OccurredAt, r.RejectedAt, r.ResolvedAt, r.ResolvedBy))
            .ToListAsync(ct);
    }
}
