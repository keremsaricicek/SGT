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
}
