using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Domain;

public static class PlayerErrors
{
    public static readonly Error NameRequired = new("Player.NameRequired", "Ad ve soyad zorunludur (en çok 100 karakter).");
    public static readonly Error InvalidNationality = new("Player.InvalidNationality", "Uyruk 2 harfli ülke kodu olmalıdır (ör. CY, TR).");
    public static readonly Error DocumentRequired = new("Player.DocumentRequired", "Kimlik belgesi numarası zorunludur.");
    public static readonly Error Underage = new("Player.Underage", "18 yaşından küçük oyuncu kaydedilemez.");
    public static readonly Error DocumentInUse = new("Player.DocumentInUse", "Bu belge ile kayıtlı başka bir oyuncu var.", ErrorKind.Conflict);
    public static readonly Error InvalidCardNumber = new("Player.InvalidCardNumber", "Kart numarası 4-20 harf/rakam olmalıdır.");
    public static readonly Error CardInUse = new("Player.CardInUse", "Bu kart numarası kullanımda.", ErrorKind.Conflict);
    public static readonly Error NoActiveCard = new("Player.NoActiveCard", "Oyuncunun aktif kartı yok.");
    public static readonly Error RestrictionNotFound = new("Player.RestrictionNotFound", "Aktif kısıtlama bulunamadı.", ErrorKind.NotFound);
    public static readonly Error FourEyesRequired = new("Player.FourEyesRequired", "Kısıtlamayı ekleyen kişi kaldıramaz; başka bir yetkili gerekir.", ErrorKind.Forbidden);
    public static readonly Error RestrictionEndInPast = new("Player.RestrictionEndInPast", "Kısıtlama bitişi gelecekte olmalıdır.");
    public static readonly Error HostUnchanged = new("Player.HostUnchanged", "Oyuncunun host'u zaten bu kullanıcı.", ErrorKind.Conflict);
    public static readonly Error FileEmpty = new("Player.FileEmpty", "Dosya boş olamaz.");
    public static readonly Error FileTooLarge = new("Player.FileTooLarge", "Dosya en çok 5 MB olabilir.");
    public static readonly Error FileTypeNotAllowed = new("Player.FileTypeNotAllowed", "Yalnızca PDF, JPEG veya PNG yüklenebilir.");
    public static readonly Error FileContentMismatch = new("Player.FileContentMismatch", "Dosya içeriği bildirilen türle uyuşmuyor.");
    public static readonly Error FileNameInvalid = new("Player.FileNameInvalid", "Dosya adı zorunludur (en çok 200 karakter).");
    public static readonly Error DocumentLimitReached = new("Player.DocumentLimitReached", "Oyuncu başına en çok 20 aktif belge olabilir.", ErrorKind.Conflict);
    public static readonly Error DocumentNotFound = new("Player.DocumentNotFound", "Belge bulunamadı veya arşivlenmiş.", ErrorKind.NotFound);
    public static readonly Error DocumentFileMissing = new("Player.DocumentFileMissing", "Belge dosyası depolamada bulunamadı.", ErrorKind.Conflict);
    public static readonly Error DocumentCorrupt = new("Player.DocumentCorrupt", "Belge dosyasının özeti uyuşmuyor; dosya bozulmuş olabilir.", ErrorKind.Conflict);
    public static readonly Error RestrictionAlreadyActive = new("Player.RestrictionAlreadyActive", "Bu türden aktif bir kısıt zaten var.", ErrorKind.Conflict);
    public static readonly Error PlayerRestricted = new("Player.Restricted", "Oyuncunun engelleyen bir kısıtı var (yasak veya kendini dışlama).", ErrorKind.Forbidden);
    public static readonly Error PreferencesInvalid = new("Player.PreferencesInvalid", "Tercih alanları en çok 100, not en çok 300 karakter olabilir.");
    public static readonly Error PlayerNotFound = new("Player.NotFound", "Oyuncu bulunamadı.", ErrorKind.NotFound);
}
