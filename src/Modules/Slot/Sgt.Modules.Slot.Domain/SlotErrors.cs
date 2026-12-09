using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

public static class SlotErrors
{
    /// <summary>Veritabanındaki sütun uzunluklarıyla aynı üst sınırlar; aşım 500 yerine doğrulama hatası olur.</summary>
    public const int MaxReferenceLength = 200;

    public const int MaxNoteLength = 500;

    public const int MaxMachineFieldLength = 100;

    public static readonly Error InvalidAssetNumber = new("Slot.InvalidAssetNumber", "Varlık numarası 1-30 karakter (harf, rakam, -) olmalıdır.");
    public static readonly Error InvalidDenomination = new("Slot.InvalidDenomination", "Kupür sıfırdan büyük olmalıdır.");
    public static readonly Error InvalidTheoreticalHold = new("Slot.InvalidTheoreticalHold", "Teorik hold yüzdesi 0 ile 100 arasında, en çok 2 ondalıklı olmalıdır.");
    public static readonly Error UnsupportedCurrency = new("Slot.UnsupportedCurrency", "Desteklenen para birimleri: TRY, EUR, GBP, USD.");
    public static readonly Error AssetNumberTaken = new("Slot.AssetNumberTaken", "Bu varlık numarası kullanımda.", ErrorKind.Conflict);
    public static readonly Error MachineNotFound = new("Slot.MachineNotFound", "Makine bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidMeters = new("Slot.InvalidMeters", "Sayaçlar negatif olamaz; tutarlar en çok 2 ondalıklı olmalıdır.");
    public static readonly Error MeterWentBackwards = new("Slot.MeterWentBackwards", "Sayaç önceki okumadan küçük; sıfırlandıysa işaretleyin, hata ise düzeltme (adjustment) girin.", ErrorKind.Conflict);
    public static readonly Error ReadingNotAfterPrevious = new("Slot.ReadingNotAfterPrevious", "Okuma zamanı önceki okumadan sonra olmalıdır.", ErrorKind.Conflict);
    public static readonly Error ResetNoteRequired = new("Slot.ResetNoteRequired", "Sayaç sıfırlama için açıklama zorunludur.");
    public static readonly Error ReferenceRequired = new("Slot.ReferenceRequired", "Referans (idempotency anahtarı) zorunludur.");
    public static readonly Error DuplicateRequestMismatch = new("Slot.DuplicateRequestMismatch", "Bu referans farklı içerikle daha önce kullanıldı.", ErrorKind.Conflict);
    public static readonly Error AdjustmentNoteRequired = new("Slot.AdjustmentNoteRequired", "Düzeltme için açıklama zorunludur.");
    public static readonly Error AdjustmentEmpty = new("Slot.AdjustmentEmpty", "Düzeltme tutarları hepsi sıfır olamaz; tutarlar en çok 2 ondalıklı olmalıdır.");
    public static readonly Error InvalidIncident = new("Slot.InvalidIncident", "Kayıt türü ve açıklama (en çok 500 karakter) zorunludur.");
    public static readonly Error IncidentNotFound = new("Slot.IncidentNotFound", "Arıza/bakım kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error IncidentAlreadyClosed = new("Slot.IncidentAlreadyClosed", "Kayıt zaten kapalı.", ErrorKind.Conflict);
    public static readonly Error ResolutionRequired = new("Slot.ResolutionRequired", "Kapatma için çözüm açıklaması zorunludur.");
    public static readonly Error AlertNotFound = new("Slot.AlertNotFound", "Uyarı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidRange = new("Slot.InvalidRange", "Tarih aralığı geçersiz (en çok 31 gün).");
    public static readonly Error ReadingInFuture = new("Slot.ReadingInFuture", "Okuma zamanı gelecekte olamaz (en çok 5 dakika saat farkı kabul edilir).");
    public static readonly Error ReadingTooOld = new("Slot.ReadingTooOld", "Okuma zamanı 1 yıldan eski olamaz.");
    public static readonly Error CorrectionNoteRequired = new("Slot.CorrectionNoteRequired", "Durum düzeltmesi için açıklama (en çok 500 karakter) zorunludur.");
    public static readonly Error InvalidCorrectionState = new("Slot.InvalidCorrectionState", "Düzeltilen son okuma zamanı ve sayaçlar geçerli olmalıdır.");
    public static readonly Error CorrectionNotFound = new("Slot.CorrectionNotFound", "Durum düzeltme isteği bulunamadı.", ErrorKind.NotFound);
    public static readonly Error CorrectionExpired = new("Slot.CorrectionExpired", "Düzeltme isteğinin süresi doldu (24 saat); yeniden isteyin.", ErrorKind.Conflict);
    public static readonly Error MachineChangedSinceRequest = new("Slot.MachineChangedSinceRequest", "Makine isteğten sonra değişti (yeni okuma veya düzeltme); isteği yeniden açın.", ErrorKind.Conflict);
    public static readonly Error CorrectionBeforeLastReading = new("Slot.CorrectionBeforeLastReading", "Yeni son okuma zamanı kayıtlı son okumadan eski; kayıtları geçersiz saymak için açıkça onaylayın (supersedesReadings).", ErrorKind.Conflict);
    public static readonly Error InvalidCsv = new("Slot.InvalidCsv", "CSV başlığı geçersiz veya satır sayısı sınırı (5000) aşıldı.");
    public static readonly Error CsvTooLarge = new("Slot.CsvTooLarge", "CSV boyutu sınırı (4 MiB) aşıldı; dosyayı bölün.");
    public static readonly Error ReferenceTooLong = new("Slot.ReferenceTooLong", "Referans en çok 200 karakter olabilir.");
    public static readonly Error NoteTooLong = new("Slot.NoteTooLong", "Açıklama en çok 500 karakter olabilir.");
    public static readonly Error MachineFieldTooLong = new("Slot.MachineFieldTooLong", "Konum, marka ve model en çok 100 karakter olabilir.");
    public static readonly Error ResultTooLarge = new("Slot.ResultTooLarge", "Sonuç çok büyük; tarih aralığını veya makineyi daraltın.");
    public static readonly Error InvalidCsvRow = new("Slot.InvalidCsvRow", "Satır biçimi geçersiz.");
    public static readonly Error HandpayNotFound = new("Slot.HandpayNotFound", "El ödemesi kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidHandpay = new("Slot.InvalidHandpay", "El ödemesi: varlık numarası, tür, tutar (> 0, en çok 2 ondalık), para birimi ve açıklama zorunludur.");
    public static readonly Error InvalidTaxPercent = new("Slot.InvalidTaxPercent", "Vergi kesinti oranı 0 ile 100 (hariç) arasında, en çok 2 ondalıklı olmalıdır; net tutar sıfırdan büyük olmalıdır.");
    public static readonly Error HandpayNotApproved = new("Slot.HandpayNotApproved", "El ödemesi onaylı durumda değil.", ErrorKind.Conflict);
    public static readonly Error DropCountNotFound = new("Slot.DropCountNotFound", "Sayım kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidDropCount = new("Slot.InvalidDropCount", "Sayılan tutar sıfırdan küçük olamaz ve en çok 2 ondalıklı olmalıdır; açıklama en çok 500 karakter.");
    public static readonly Error NoMeterForCount = new("Slot.NoMeterForCount", "Sayım için makinenin en az bir sayaç okuması olmalıdır.", ErrorKind.Conflict);
    public static readonly Error DropCountAlreadyReversed = new("Slot.DropCountAlreadyReversed", "Bu sayım için ters kayıt isteği zaten var veya uygulandı.", ErrorKind.Conflict);
    public static readonly Error ReversalNotFound = new("Slot.ReversalNotFound", "Ters kayıt isteği bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ReversalNoteRequired = new("Slot.ReversalNoteRequired", "Ters kayıt için açıklama (en çok 500 karakter) zorunludur.");
    public static readonly Error SessionNotFound = new("Slot.SessionNotFound", "Oyuncu oturumu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error SessionAlreadyEnded = new("Slot.SessionAlreadyEnded", "Oturum zaten kapandı.", ErrorKind.Conflict);
    public static readonly Error MachineHasOpenSession = new("Slot.MachineHasOpenSession", "Makinede açık oyuncu oturumu var.", ErrorKind.Conflict);
    public static readonly Error PlayerHasOpenSession = new("Slot.PlayerHasOpenSession", "Oyuncunun açık slot oturumu var.", ErrorKind.Conflict);
    public static readonly Error SessionMeterWentBackwards = new("Slot.SessionMeterWentBackwards", "Oturum sayaçları geriye gitti (sıfırlama?); oturumu yönetici kapatsın.", ErrorKind.Conflict);
    public static readonly Error PlayerRestricted = new("Slot.PlayerRestricted", "Oyuncu kısıtlı; slot oturumu açılamaz.", ErrorKind.Forbidden);
    public static readonly Error PlayerNotFound = new("Slot.PlayerNotFound", "Oyuncu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidFeed = new("Slot.InvalidFeed", "Kaynak verisi çözümlenemedi veya sınırı (5000 kayıt, 4 MiB) aştı.");
    public static readonly Error UnknownSource = new("Slot.UnknownSource", "Bilinmeyen veri kaynağı.");
    public static readonly Error InvalidVendorMapping = new("Slot.InvalidVendorMapping", "Kaynak makine kodu (1-60 karakter) ve geçerli varlık numarası gerekir.");
    public static readonly Error InvalidTitoTicket = new("Slot.InvalidTitoTicket", "TITO bileti: doğrulama numarası (8-24 rakam), varlık numarası, tutar (> 0, en çok 2 ondalık), para birimi ve geçerlilik (1-365 gün) gerekir.");
    public static readonly Error TitoNotFound = new("Slot.TitoNotFound", "TITO bileti bulunamadı.", ErrorKind.NotFound);
    public static readonly Error TitoExpired = new("Slot.TitoExpired", "Biletin süresi dolmuş.", ErrorKind.Conflict);
    public static readonly Error TitoNotRedeemable = new("Slot.TitoNotRedeemable", "Bilet bozdurulabilir durumda değil (iptal, ödenmiş veya süresi dolmuş olabilir).", ErrorKind.Conflict);
    public static readonly Error TitoNotVoidable = new("Slot.TitoNotVoidable", "Bilet iptal edilemez (durumu uygun değil, iptal daha önce istendi veya süresi doldu).", ErrorKind.Conflict);
    public static readonly Error TitoVoidNoteRequired = new("Slot.TitoVoidNoteRequired", "İptal için açıklama (en çok 500 karakter) zorunludur.");
    public static readonly Error TitoSameActor = new("Slot.TitoSameActor", "Bileti basan kişi onu bozdurmaz/onaylamaz; başka bir yetkili gerekir.", ErrorKind.Forbidden);
    public static readonly Error TitoMachineMismatch = new("Slot.TitoMachineMismatch", "Bilet kayıtlı bir makineye ve makinenin para birimine bağlı olmalıdır.");
    public static readonly Error TitoValidationTaken = new("Slot.TitoValidationTaken", "Bu doğrulama numarası başka bir biletle kayıtlı.", ErrorKind.Conflict);
}
