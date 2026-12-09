using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Application.Ports;

/// <summary>Bir masanın anlık durumu (Spec 030 KK1). Kişisel veri taşımaz.</summary>
public sealed record LiveTableState(string TableCode, string Currency, int Seats, int Players, decimal ChipsInFront, decimal PlayedAmount);

/// <summary>Salonun anlık görüntüsü: açık masalar ve slot durum sayıları.</summary>
public sealed record LiveFloorSnapshot(IReadOnlyList<LiveTableState> OpenTables, int SlotsTotal, int SlotsPlaying, int SlotsIdle, int SlotsOffline);

/// <summary>
/// Salonun anlık görüntüsünü sağlayan kaynak. Gerçek uygulaması GamingFloor Contracts sorgusuna dayanacaktır; sağlayan yoksa null döner (KK4).
/// </summary>
public interface ILiveFloorSource
{
    Task<LiveFloorSnapshot?> Snapshot(TenantId tenantId, CancellationToken ct);
}

public sealed record ActiveTarget(TargetPeriod Period, TargetKind Kind, string Currency, decimal Amount, DateTimeOffset ApprovedAt);

public sealed record TargetProposalView(
    Guid Id, string Period, string Kind, string Currency, decimal Amount, string Note, string Status,
    DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt);

public sealed record TargetProposalFilter(DecisionStatus? Status, DateTimeOffset? BeforeRequestedAt, Guid? BeforeId, int Take);

public interface ITargetRepository
{
    Task<PerformanceTargetProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct);

    void Add(PerformanceTargetProposal proposal);

    /// <summary>Aynı (dönem, tür, para birimi) için karar bekleyen öneri var mı.</summary>
    Task<bool> HasPending(TenantId tenantId, TargetPeriod period, TargetKind kind, string currency, CancellationToken ct);

    /// <summary>Karar alanlarını yazar (aynı unit of work içinde).</summary>
    void SaveDecision(PerformanceTargetProposal proposal);

    Task<IReadOnlyList<ActiveTarget>> Active(TenantId tenantId, CancellationToken ct);

    Task<IReadOnlyList<TargetProposalView>> List(TenantId tenantId, TargetProposalFilter filter, CancellationToken ct);
}

public interface IReportingOutbox
{
    void Add(IIntegrationEvent integrationEvent);
}

public interface IReportingUnitOfWork : IUnitOfWork
{
}

public sealed record OfficialSettingsProposalView(
    Guid Id, bool Enabled, IReadOnlyDictionary<string, decimal> Thresholds, decimal? TaxPercent, string? TaxNumber, string Status,
    DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt);

public interface IOfficialSettingsRepository
{
    Task<OfficialSettingsProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct);

    void Add(OfficialSettingsProposal proposal);

    Task<bool> HasPending(TenantId tenantId, CancellationToken ct);

    void SaveDecision(OfficialSettingsProposal proposal);

    /// <summary>Yürürlükteki ayar: onaylanan en son öneri; yoksa varsayılan (kapalı).</summary>
    Task<OfficialReportSettings> Active(TenantId tenantId, CancellationToken ct);

    Task<IReadOnlyList<OfficialSettingsProposalView>> List(TenantId tenantId, TargetProposalFilter filter, CancellationToken ct);
}
