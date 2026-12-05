using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Application.Rfid;

/// <summary>Okuyucudan gelen kart kimliği; vendor/protokol ayrıntısı adaptörde kalır (Spec 029 KK1).</summary>
public sealed record RfidReading(string CardUid);

/// <summary>Karta yazılacak veri: oyuncu numarası ve kart numarası. Kişisel veri (ad, belge) yazılmaz.</summary>
public sealed record RfidCardData(string PlayerNumber, string CardUid);

/// <summary>Cihaz bağımsız RFID okuyucu portu. Adaptörler Infrastructure'dadır.</summary>
public interface IRfidReader
{
    /// <summary>Terminaldeki okuyucudan bir kart okur; okuma yapılamazsa hata döner.</summary>
    Task<Result<RfidReading>> Read(string terminal, CancellationToken ct);
}

/// <summary>Cihaz bağımsız RFID kart yazıcı portu (resepsiyon basımı). Adaptörler Infrastructure'dadır.</summary>
public interface IRfidWriter
{
    Task<Result> Write(string terminal, RfidCardData data, CancellationToken ct);
}

/// <summary>
/// Kart numarasından oyuncu bulur. Gerçek eşleme CasinoPlayer.Contracts üzerinden yapılacak bir adaptörle bağlanır
/// (CasinoPlayer modülünde kart sorgusu sözleşmesi gerekir); o zamana kadar varsayılan adaptör yapılandırılmamış döner.
/// </summary>
public interface IPlayerCardResolver
{
    /// <summary>Kart tanınmıyor veya etkin değilse null.</summary>
    Task<Guid?> FindPlayerByCard(TenantId tenantId, string cardUid, CancellationToken ct);
}
