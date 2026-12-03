using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Contracts;

/// <summary>
/// Oyuncunun işlem görüp göremeyeceği (Spec 005 KK10, Spec 024 KK3). Kasa, masa ve loyalty bunu sorar.
/// IsRestricted: yasak veya kendini dışlama var, değer veren işlem yapılamaz. HasWarning: yalnızca kara liste (engellemez).
/// ActiveRestrictions: aktif kısıt türü adları (Banned, SelfExcluded, Blacklisted).
/// </summary>
public sealed record PlayerStatusDto(
    Guid PlayerId, string PlayerNumber, bool IsRestricted, bool HasWarning = false, IReadOnlyList<string>? ActiveRestrictions = null);

public interface IPlayerStatusQuery
{
    /// <summary>Oyuncu yoksa null.</summary>
    Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct);

    /// <summary>
    /// Birçok oyuncunun durumu tek okumada (N+1 yok); olmayanlar sonuçta yer almaz. Varsayılan gerçekleme tek tek sorar; asıl gerçekleme tek sorgu yapar.
    /// </summary>
    async Task<IReadOnlyDictionary<Guid, PlayerStatusDto>> GetStatuses(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        var result = new Dictionary<Guid, PlayerStatusDto>();
        foreach (var id in playerIds.Distinct())
        {
            if (await GetStatus(tenantId, id, ct) is { } status)
            {
                result[id] = status;
            }
        }

        return result;
    }
}

/// <summary>Oyuncu üzerinde bir işlem yapıldı. Özet yalnızca oyuncu numarası içerir (KK11).</summary>
public sealed record PlayerChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid PlayerId,
    string PlayerNumber,
    string Kind,
    string Detail) : IAuditableEvent
{
    public string Summary => $"Oyuncu {PlayerNumber}: {Kind} {Detail}".TrimEnd();
}

public sealed record HostPlayerDto(Guid PlayerId, string PlayerNumber);

/// <summary>Host'un oyuncuları (Spec 020 KK4); host portföyü gibi ekranlar kullanır.</summary>
public interface IHostPortfolioQuery
{
    Task<IReadOnlyList<HostPlayerDto>> PlayersOf(TenantId tenantId, Guid hostUserId, CancellationToken ct);
}

/// <summary>
/// Oyuncunun doğum günü (Spec 026 KK4). EventId (tenant, oyuncu, yıl)dan deterministiktir; kişisel veri taşımaz.
/// Loyalty host hatırlatması ve comp önerisi bunu tüketir.
/// </summary>
public sealed record PlayerBirthdayV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    Guid PlayerId,
    string PlayerNumber,
    DateOnly Date,
    Guid? HostUserId) : IIntegrationEvent;

/// <summary>Asgari giriş yaşı değişti (denetime düşer; Spec 023 KK8).</summary>
public sealed record EntrySettingsChangedV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, int PreviousMinimumAge, int MinimumAge) : IAuditableEvent
{
    public string Summary => $"Asgari giriş yaşı: {PreviousMinimumAge} -> {MinimumAge}";
}

/// <summary>
/// Kart eşleşmesi (Spec 023 KK2). Kart numarası/UID kişisel veri sayılır: sonuç yalnızca oyuncu kimliği, numarası ve durumudur.
/// </summary>
public sealed record PlayerCardMatchDto(Guid PlayerId, string PlayerNumber, bool IsRestricted);

public interface IPlayerCardQuery
{
    /// <summary>Aktif kartın sahibi; kart yok, iptal veya biçimi geçersizse null. Kart değeri loglanmaz.</summary>
    Task<PlayerCardMatchDto?> FindByCard(TenantId tenantId, string cardUid, CancellationToken ct);
}
