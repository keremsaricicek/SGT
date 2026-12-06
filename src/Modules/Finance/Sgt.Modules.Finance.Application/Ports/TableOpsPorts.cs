using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

/// <summary>Masa kodundan masa durumu (GamingFloor sözleşmesi) ve defter stoğu; masa yoksa null.</summary>
public interface ITableLookup
{
    Task<TableContext?> Get(TenantId tenantId, string tableCode, CancellationToken ct);

    /// <summary>Yalnız masanın var olup olmadığı (drop sayımı kapalı veya pasif masada da yapılır).</summary>
    Task<bool> Exists(TenantId tenantId, string tableCode, CancellationToken ct);
}

public interface IDropSessionRepository
{
    Task<DropCountSession?> Get(TenantId tenantId, Guid sessionId, CancellationToken ct);

    Task<DropCountSession?> GetOpen(TenantId tenantId, CancellationToken ct);

    /// <summary>Oturum satırını kilitler (açık transaction; Commit tamamlar): aynı oturumdaki girişler sıraya girer, aynı masa iki kez sayılmaz.</summary>
    Task Lock(TenantId tenantId, Guid sessionId, CancellationToken ct);

    /// <summary>Oturumu ve denetim olayını (outbox) ekler; Commit ile yazılır.</summary>
    void Add(DropCountSession session);

    /// <summary>Açık oturumu kapatır (tek yönlü) ve denetim olayını ekler; Commit ile yazılır.</summary>
    Task MarkClosed(DropCountSession session, CancellationToken ct);
}

public sealed record TableOpsFilter(IReadOnlyCollection<VaultOperationKind> Kinds, DecisionStatus? Status, Guid? DropSessionId, DateTimeOffset? BeforeRequestedAt, Guid? BeforeId, int Take);

public sealed record TableStockLine(string TableCode, string Instrument, string Currency, decimal Amount);

public sealed record DropSessionTotal(string Currency, decimal Expected, decimal Counted, decimal Variance, int Flagged);

public sealed record DropSessionView(
    Guid Id, DateOnly BusinessDate, string Status, DateTimeOffset OpenedAt, Guid OpenedBy, DateTimeOffset? ClosedAt, Guid? ClosedBy, int Entries, int PendingEntries,
    IReadOnlyList<DropSessionTotal> Totals);

public interface ITableOpsQuery
{
    /// <summary>Filtre SQL'de, sayfalama (RequestedAt azalan, Id azalan) <c>Take</c>'ten önce.</summary>
    Task<IReadOnlyList<VaultOperationView>> ListOperations(TenantId tenantId, TableOpsFilter filter, CancellationToken ct);

    /// <summary>Masa defter stoğu (fill − credit); yalnız sıfırdan farklı bakiyeler.</summary>
    Task<IReadOnlyList<TableStockLine>> Stock(TenantId tenantId, CancellationToken ct);

    /// <summary>Aynı masa bu oturumda onaylı veya bekleyen ve düzeltilmemiş bir sayıma sahip mi.</summary>
    Task<bool> DropCounted(TenantId tenantId, Guid sessionId, string tableCode, CancellationToken ct);

    /// <summary>Orijinal drop sayımı için reddedilmemiş bir düzeltme var mı.</summary>
    Task<bool> CorrectionExists(TenantId tenantId, Guid originalId, CancellationToken ct);

    Task<int> PendingDropEntries(TenantId tenantId, Guid sessionId, CancellationToken ct);

    Task<IReadOnlyList<DropSessionView>> ListSessions(TenantId tenantId, DateTimeOffset? beforeOpenedAt, Guid? beforeId, int take, CancellationToken ct);
}
