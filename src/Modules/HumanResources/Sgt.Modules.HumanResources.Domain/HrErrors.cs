using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

public static class HrErrors
{
    public static readonly Error NameRequired = new("Hr.NameRequired", "Ad ve soyad zorunludur (en çok 100 karakter).");
    public static readonly Error InvalidNationality = new("Hr.InvalidNationality", "Uyruk ISO 3166 iki harfli kod olmalıdır.");
    public static readonly Error DocumentRequired = new("Hr.DocumentRequired", "Kimlik belgesi numarası zorunludur.");
    public static readonly Error Underage = new("Hr.Underage", "18 yaşından küçük personel kaydedilemez.");
    public static readonly Error InvalidDate = new("Hr.InvalidDate", "Tarih geçersiz.");
    public static readonly Error DocumentInUse = new("Hr.DocumentInUse", "Bu kimlik belgesiyle kayıtlı bir personel var.", ErrorKind.Conflict);
    public static readonly Error EmployeeNotFound = new("Hr.EmployeeNotFound", "Personel bulunamadı.", ErrorKind.NotFound);
    public static readonly Error EmployeeTerminated = new("Hr.EmployeeTerminated", "Personel işten çıkmış; yeni kayıt yazılamaz.", ErrorKind.Conflict);
    public static readonly Error AlreadyTerminated = new("Hr.AlreadyTerminated", "Personel zaten işten çıkmış.", ErrorKind.Conflict);
    public static readonly Error DuplicateRequestMismatch = new("Hr.DuplicateRequestMismatch", "Aynı istek kimliği farklı içerikle kullanılmış.", ErrorKind.Conflict);
    public static readonly Error InvalidPage = new("Hr.InvalidPage", "Sayfa isteği geçersiz.");

    public static readonly Error InvalidPosition = new("Hr.InvalidPosition", "Pozisyon ve bölüm zorunludur (en çok 100 karakter).");
    public static readonly Error InvalidContractKind = new("Hr.InvalidContractKind", "Sözleşme türü geçersiz.");
    public static readonly Error InvalidContractPeriod = new("Hr.InvalidContractPeriod", "Sözleşme bitişi başlangıçtan önce olamaz; başlangıç işe başlamadan önce olamaz.");
    public static readonly Error UnsupportedCurrency = new("Hr.UnsupportedCurrency", "Desteklenmeyen para birimi (TRY, EUR, GBP, USD).");
    public static readonly Error InvalidAmount = new("Hr.InvalidAmount", "Tutar sıfırdan büyük olmalı ve en çok 2 ondalık hane içermelidir.");

    public static readonly Error InvalidDocument = new("Hr.InvalidDocument", "Belge geçersiz (PDF/JPEG/PNG, en çok 5 MB).");
    public static readonly Error DocumentNotFound = new("Hr.DocumentNotFound", "Belge bulunamadı.", ErrorKind.NotFound);
    public static readonly Error DocumentArchived = new("Hr.DocumentArchived", "Belge arşivlenmiş.", ErrorKind.Conflict);
    public static readonly Error DocumentFileMissing = new("Hr.DocumentFileMissing", "Belge dosyası bulunamadı.", ErrorKind.Conflict);
    public static readonly Error DocumentCorrupt = new("Hr.DocumentCorrupt", "Belge dosyası bozuk (özet uyuşmuyor).", ErrorKind.Conflict);
    public static readonly Error InvalidBase64 = new("Hr.InvalidBase64", "İçerik geçerli bir base64 değil.");

    public static readonly Error InvalidCredential = new("Hr.InvalidCredential", "Süreli belge geçersiz (tür, etiket, bitiş tarihi zorunlu).");
    public static readonly Error InvalidThresholds = new("Hr.InvalidThresholds", "Uyarı eşikleri 0–365 gün arasında en çok 5 değer olmalıdır.");
}
