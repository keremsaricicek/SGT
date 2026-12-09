using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Ports;

/// <summary>Okuyucudan gelen kart. Vendor/protokol ayrıntısı adaptörde kalır (Spec 023 KK7).</summary>
public sealed record CardReading(string CardNumber);

/// <summary>Kart okuyucu portu; cihaz bağımsızdır. Adaptörler Infrastructure'dadır.</summary>
public interface ICardReader
{
    /// <summary>Terminaldeki okuyucudan bir kart okur; okuma yapılamazsa hata döner.</summary>
    Task<Result<CardReading>> Read(string terminal, CancellationToken ct);
}

/// <summary>Tesis giriş ayarları (Spec 023 KK4, KK8).</summary>
public interface IEntrySettingsStore
{
    /// <summary>Ayar yoksa <see cref="EntryPolicy.DefaultMinimumAge"/>.</summary>
    Task<int> MinimumAge(TenantId tenantId, CancellationToken ct);

    /// <summary>Ayarı yazar ve değişiklik olayını aynı işlemde outbox'a koyar.</summary>
    Task Change(TenantId tenantId, int minimumAge, EntrySettingsChangedV1 change, CancellationToken ct);
}
