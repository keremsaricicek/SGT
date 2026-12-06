using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Domain;

public static class FloorErrors
{
    public static readonly Error InvalidTableCode = new("Floor.InvalidTableCode", "Masa kodu 2-20 karakter (harf, rakam, -) olmalıdır.");
    public static readonly Error InvalidLimits = new("Floor.InvalidLimits", "Min bahis sıfırdan büyük ve maks bahisten küçük/eşit olmalıdır.");
    public static readonly Error InvalidHouseEdge = new("Floor.InvalidHouseEdge", "Kasa avantajı 0-100 arasında olmalıdır.");
    public static readonly Error InvalidHandsPerHour = new("Floor.InvalidHandsPerHour", "Saatlik el sayısı 1-1000 arasında olmalıdır.");
    public static readonly Error UnsupportedCurrency = new("Floor.UnsupportedCurrency", "Desteklenen para birimleri: TRY, EUR, GBP, USD.");
    public static readonly Error TableCodeTaken = new("Floor.TableCodeTaken", "Bu masa kodu kullanımda.", ErrorKind.Conflict);
    public static readonly Error TableNotFound = new("Floor.TableNotFound", "Masa bulunamadı.", ErrorKind.NotFound);
    public static readonly Error TableAlreadyOpen = new("Floor.TableAlreadyOpen", "Masa zaten açık.", ErrorKind.Conflict);
    public static readonly Error TableNotOpen = new("Floor.TableNotOpen", "Masa açık değil.", ErrorKind.Conflict);
    public static readonly Error TableInactive = new("Floor.TableInactive", "Masa pasif; önce etkinleştirin.", ErrorKind.Conflict);
    public static readonly Error TableOpenCannotDeactivate = new("Floor.TableOpenCannotDeactivate", "Açık masa pasife alınamaz; önce kapatın.", ErrorKind.Conflict);
    public static readonly Error InvalidClosingStock = new("Floor.InvalidClosingStock", "Kapanış envanteri negatif olamaz ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error RatingsStillRunning = new("Floor.RatingsStillRunning", "Masada süren rating var; önce bitirin.", ErrorKind.Conflict);
    public static readonly Error PlayerNotFound = new("Floor.PlayerNotFound", "Oyuncu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerRestricted = new("Floor.PlayerRestricted", "Oyuncu kısıtlı.", ErrorKind.Forbidden);
    public static readonly Error PlayerAlreadyRated = new("Floor.PlayerAlreadyRated", "Oyuncunun süren bir rating'i var.", ErrorKind.Conflict);
    public static readonly Error RatingNotFound = new("Floor.RatingNotFound", "Rating bulunamadı.", ErrorKind.NotFound);
    public static readonly Error RatingNotRunning = new("Floor.RatingNotRunning", "Rating zaten bitmiş.", ErrorKind.Conflict);
    public static readonly Error RatingNotFinished = new("Floor.RatingNotFinished", "Yalnızca bitmiş rating düzeltilebilir.", ErrorKind.Conflict);
    public static readonly Error BetOutsideLimits = new("Floor.BetOutsideLimits", "Ortalama bahis masa limitleri dışında veya 2 haneden fazla ondalıklı.");
    public static readonly Error InvalidResult = new("Floor.InvalidResult", "Oyuncu sonucu en çok 2 ondalıklı olmalıdır.");

    public static readonly Error InvalidTerminalCode = new("Floor.InvalidTerminalCode", "Terminal kodu 2-100 karakter (harf, rakam, - _ .) olmalı ve IP: ile başlamamalıdır.");
    public static readonly Error TerminalAlreadyRegistered = new("Floor.TerminalAlreadyRegistered", "Bu cihaz zaten kayıtlı.", ErrorKind.Conflict);
    public static readonly Error TerminalNotFound = new("Floor.TerminalNotFound", "Cihaz kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error TerminalAlreadyRevoked = new("Floor.TerminalAlreadyRevoked", "Cihaz kaydı zaten iptal edilmiş.", ErrorKind.Conflict);
    public static readonly Error DeviceNotRegistered = new("Floor.DeviceNotRegistered", "Bu işlem yalnızca casinoya kayıtlı cihazdan yapılabilir.", ErrorKind.Forbidden);
    public static readonly Error DeviceLocked = new("Floor.DeviceLocked", "Çok sayıda hatalı deneme: cihaz geçici olarak kilitlendi. Daha sonra tekrar deneyin.", ErrorKind.Forbidden);
    public static readonly Error InsufficientChips = new("Floor.InsufficientChips", "Oyuncunun önündeki chip eksiye düşemez.", ErrorKind.Conflict);
    public static readonly Error DuplicateRequestMismatch = new("Floor.DuplicateRequestMismatch", "Bu istek kimliği farklı içerikle zaten kullanılmış.", ErrorKind.Conflict);
    public static readonly Error NoHandsRecorded = new("Floor.NoHandsRecorded", "Rating'de kayıtlı el yok; ortalama bahis hesaplanamaz.", ErrorKind.Conflict);
    public static readonly Error InvalidSeat = new("Floor.InvalidSeat", "Koltuk 1-12 arasında olmalıdır.");
    public static readonly Error SeatTaken = new("Floor.SeatTaken", "Bu koltukta süren bir rating var.", ErrorKind.Conflict);
    public static readonly Error InvalidChipAmount = new("Floor.InvalidChipAmount", "Chip tutarı geçersiz (en çok 2 ondalık; başlangıç ≥ 0; düzeltme ≠ 0).");
    public static readonly Error InvalidOpeningStock = new("Floor.InvalidOpeningStock", "Açılış stoğu 0 veya büyük, en çok 2 ondalıklı olmalıdır.");
    public static readonly Error RfidNotConfigured = new("Floor.RfidNotConfigured", "RFID cihazı yapılandırılmadı; oyuncuyu elle seçin.", ErrorKind.Conflict);
    public static readonly Error RfidNoCard = new("Floor.RfidNoCard", "Okuyucuda kart yok.", ErrorKind.Conflict);
    public static readonly Error CardNotRecognized = new("Floor.CardNotRecognized", "Kart tanınmadı veya oyuncu bulunamadı.", ErrorKind.NotFound);
}
