using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Ports;

/// <summary>Kısıt satırının durum kararı için gereken alanları (tür, bitiş, kaldırılma).</summary>
public sealed record RestrictionLight(RestrictionType Type, DateTimeOffset? Until, DateTimeOffset? RemovedAt)
{
    public bool IsActiveAt(DateTimeOffset at) => RemovedAt is null && (Until is null || Until > at);
}

/// <summary>Oyuncunun durum/kart çözümü için hafif görünümü; kişisel veri (ad, belge, telefon) içermez.</summary>
public sealed record PlayerLight(Guid Id, string Number, IReadOnlyList<RestrictionLight> Restrictions)
{
    public bool IsRestricted(DateTimeOffset at) => Restrictions.Any(r => r.Type.Blocks() && r.IsActiveAt(at));

    public bool HasWarning(DateTimeOffset at) => Restrictions.Any(r => !r.Type.Blocks() && r.IsActiveAt(at));
}
