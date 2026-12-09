using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Contracts;

/// <summary>Oyuncunun şu an oynadığı yer (Spec 007 KK7).</summary>
public sealed record PlayerLocationDto(Guid PlayerId, string TableCode, DateTimeOffset Since);

public interface IPlayerLocationQuery
{
    /// <summary>Süren rating yoksa null.</summary>
    Task<PlayerLocationDto?> CurrentLocation(TenantId tenantId, Guid playerId, CancellationToken ct);
}

/// <summary>Masa veya rating üzerinde işlem (denetim).</summary>
public sealed record FloorChangedV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, string Kind, string Detail) : IAuditableEvent
{
    public string Summary => $"Canlı oyun: {Kind} {Detail}".TrimEnd();
}

/// <summary>Rating bitti veya düzeltildi; loyalty puanı bu olaydan hesaplanır (KK8). Düzeltmede değerler günceldir.</summary>
public sealed record PlayerRatedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid RatingId,
    Guid PlayerId,
    string TableCode,
    string Currency,
    decimal AverageBet,
    decimal? PlayerResult,
    decimal TheoreticalWin,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    bool IsCorrection) : IAuditableEvent
{
    public string Summary => $"Rating {(IsCorrection ? "düzeltildi" : "bitti")}: {TableCode} ort. bahis {AverageBet} {Currency}, teorik {TheoreticalWin}";
}

/// <summary>
/// Inspector el sonu veya chip düzeltmesi (Spec 027 KK8). Kind: "Hand" (bahis + oyuncu chip değişimi) | "Adjustment" (oyuncu chip getirdi/çekti).
/// ChipDelta işaretlidir (+ oyuncu kazandı, − kaybetti). RequestId istemci idempotency anahtarıdır; tüketici bunu tekrar işlemde anahtar yapmalıdır.
/// Finans oyuncu hesabı el sonucunu yalnız Kind = "Hand" olaylarından türetir. Seat yoksa null. Kişisel veri yoktur.
/// </summary>
public sealed record PlayerChipsChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid RequestId,
    Guid RatingId,
    Guid PlayerId,
    Guid TableId,
    string TableCode,
    string Currency,
    int? Seat,
    string Kind,
    decimal Bet,
    decimal ChipDelta,
    decimal ChipsInFront,
    decimal TotalWagered,
    int HandCount) : IAuditableEvent
{
    public string Summary => $"Chip {Kind}: {TableCode} değişim {ChipDelta} {Currency}, önünde {ChipsInFront}";
}

/// <summary>
/// Tek slot veri giriş sözleşmesi (docs/kararlar.md bölüm 3): NEXIO adaptörü ve S Slot sayaç okumalarını bu olayla
/// bildirir. Source: "Nexio" | "SSlot". Reference, kaynağın okuma kimliğidir (idempotency). Sayaçlar birikimlidir.
/// </summary>
public sealed record SlotMetersReportedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    string Source,
    string Reference,
    string AssetNumber,
    DateTimeOffset ReadAt,
    decimal CoinIn,
    decimal CoinOut,
    decimal Jackpot,
    long GamesPlayed,
    bool IsReset,
    string? Note) : IIntegrationEvent;

/// <summary>Finance'in fill/credit/drop için masa kodundan okuduğu masa durumu (Spec 055). Kişisel veri yoktur.</summary>
public sealed record TableInfoDto(string Code, string Currency, bool IsActive, bool IsOpen);

public interface ITableDirectoryQuery
{
    /// <summary>Kod normalleştirilmiş aranır; yoksa null.</summary>
    Task<TableInfoDto?> Find(TenantId tenantId, string tableCode, CancellationToken ct);
}
