using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public static class HotelErrors
{
    public static readonly Error DuplicateRequestMismatch = new("Hotel.DuplicateRequestMismatch", "Bu istek anahtarı farklı bir istek için kullanılmış.", ErrorKind.Conflict);
    public static readonly Error NameRequired = new("Hotel.NameRequired", "Ad zorunludur (en çok 100 karakter).");
    public static readonly Error CodeInvalid = new("Hotel.CodeInvalid", "Kod geçersiz (harf/rakam/tire, harf-rakamla başlar).");
    public static readonly Error CodeTaken = new("Hotel.CodeTaken", "Bu kod kullanılıyor.", ErrorKind.Conflict);
    public static readonly Error UnsupportedCurrency = new("Hotel.UnsupportedCurrency", "Desteklenmeyen para birimi.");
    public static readonly Error InvalidAmount = new("Hotel.InvalidAmount", "Tutar sıfırdan büyük ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error InvalidTaxRate = new("Hotel.InvalidTaxRate", "Vergi oranı 0–100 arasında ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error InvalidOccupancy = new("Hotel.InvalidOccupancy", "Kişi sayısı geçersiz (oda tipi azami kişisini aşamaz; 1–10).");
    public static readonly Error InvalidFloor = new("Hotel.InvalidFloor", "Kat geçersiz.");
    public static readonly Error RoomTypeNotFound = new("Hotel.RoomTypeNotFound", "Oda tipi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error RoomNotFound = new("Hotel.RoomNotFound", "Oda bulunamadı.", ErrorKind.NotFound);
    public static readonly Error GuestNotFound = new("Hotel.GuestNotFound", "Misafir bulunamadı.", ErrorKind.NotFound);
    public static readonly Error GuestInvalid = new("Hotel.GuestInvalid", "Misafir bilgisi geçersiz (ad, soyad, ISO 2 harf uyruk, belge türü ve numarası zorunlu).");
    public static readonly Error GuestDocumentTaken = new("Hotel.GuestDocumentTaken", "Bu belgeyle kayıtlı başka bir misafir var.", ErrorKind.Conflict);
    public static readonly Error ReservationNotFound = new("Hotel.ReservationNotFound", "Rezervasyon bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidRange = new("Hotel.InvalidRange", "Tarih aralığı geçersiz (başlangıç < bitiş; müsaitlikte en çok 60 gün, listelerde en çok 366 gün).");
    public static readonly Error InvalidStay = new("Hotel.InvalidStay", "Tarihler geçersiz (çıkış > giriş, en çok 60 gece, giriş geçmişte olamaz).");
    public static readonly Error SourcePlayerRequired = new("Hotel.SourcePlayerRequired", "Casino kaynaklı talepte oyuncu zorunludur.");
    public static readonly Error NoAvailability = new("Hotel.NoAvailability", "Bu tarihlerde bu oda tipinde boş oda yok.", ErrorKind.Conflict);
    public static readonly Error InvalidStatus = new("Hotel.InvalidStatus", "Rezervasyonun durumu bu işleme uygun değil.", ErrorKind.Conflict);
    public static readonly Error NotYetArrival = new("Hotel.NotYetArrival", "Giriş tarihi gelmedi.", ErrorKind.Conflict);
    public static readonly Error NoShowTooEarly = new("Hotel.NoShowTooEarly", "Giriş tarihi geçmeden no-show işaretlenemez.", ErrorKind.Conflict);
    public static readonly Error GuestRequired = new("Hotel.GuestRequired", "Misafir atanmadan giriş yapılamaz.", ErrorKind.Conflict);
    public static readonly Error RoomTypeMismatch = new("Hotel.RoomTypeMismatch", "Oda, rezervasyonun oda tipinde değil.", ErrorKind.Conflict);
    public static readonly Error RoomNotReady = new("Hotel.RoomNotReady", "Oda temiz/denetlenmiş değil.", ErrorKind.Conflict);
    public static readonly Error RoomOccupied = new("Hotel.RoomOccupied", "Odada başka bir konaklama var.", ErrorKind.Conflict);
    public static readonly Error GuestAlreadyLinked = new("Hotel.GuestAlreadyLinked", "Misafir başka bir oyuncuya bağlı.", ErrorKind.Conflict);
    public static readonly Error PlayerAlreadyLinked = new("Hotel.PlayerAlreadyLinked", "Oyuncu başka bir misafire bağlı.", ErrorKind.Conflict);
    public static readonly Error PlayerNotFound = new("Hotel.PlayerNotFound", "Oyuncu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerRestricted = new("Hotel.PlayerRestricted", "Kısıtlı oyuncu için bu işlem yapılamaz.", ErrorKind.Forbidden);
    public static readonly Error FolioNotFound = new("Hotel.FolioNotFound", "Folio bulunamadı.", ErrorKind.NotFound);
    public static readonly Error FolioClosed = new("Hotel.FolioClosed", "Folio kapalı.", ErrorKind.Conflict);
    public static readonly Error FolioNotSettled = new("Hotel.FolioNotSettled", "Folio bakiyesi sıfır değil; çıkış yapılamaz.", ErrorKind.Conflict);
    public static readonly Error StayNotInHouse = new("Hotel.StayNotInHouse", "Konaklama giriş yapmış durumda değil.", ErrorKind.Conflict);
    public static readonly Error InvalidEntryKind = new("Hotel.InvalidEntryKind", "Kalem veya ödeme türü geçersiz.");
    public static readonly Error InvalidDescription = new("Hotel.InvalidDescription", "Açıklama zorunludur (en çok 200 karakter).");
    public static readonly Error InvalidPayment = new("Hotel.InvalidPayment", "Ödeme geçersiz: tutar > 0 (en çok 2 ondalık); comp için oyuncu gerekir.");
    public static readonly Error OverPayment = new("Hotel.OverPayment", "Ödeme kalan bakiyeyi aşamaz (depozito hariç).", ErrorKind.Conflict);
    public static readonly Error ExchangeRateMissing = new("Hotel.ExchangeRateMissing", "Ödeme para birimi için kur tanımlı değil.", ErrorKind.Conflict);
    public static readonly Error EntryNotFound = new("Hotel.EntryNotFound", "Folio kalemi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error EntryNotReversible = new("Hotel.EntryNotReversible", "Bu kalem düzeltilemez (ters kayıt, zaten düzeltilmiş veya bekleyen istek var).", ErrorKind.Conflict);
    public static readonly Error ReversalNotFound = new("Hotel.ReversalNotFound", "Düzeltme isteği bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ReversalPending = new("Hotel.ReversalPending", "Bekleyen düzeltme isteği varken folio kapatılamaz.", ErrorKind.Conflict);
    public static readonly Error NoteRequired = new("Hotel.NoteRequired", "Açıklama zorunludur (en çok 500 karakter).");
    public static readonly Error CompInsufficient = new("Hotel.CompInsufficient", "Oyuncunun oda comp hakkı yetersiz.", ErrorKind.Conflict);
    public static readonly Error CompPlayerRequired = new("Hotel.CompPlayerRequired", "Comp ödemesi için rezervasyonda oyuncu bulunmalı.", ErrorKind.Conflict);
    public static readonly Error ProposalNotFound = new("Hotel.ProposalNotFound", "Öneri bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ReasonRequired = new("Hotel.ReasonRequired", "Gerekçe zorunludur.");
}
