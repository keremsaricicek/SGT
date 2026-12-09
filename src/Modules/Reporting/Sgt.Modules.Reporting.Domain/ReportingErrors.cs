using Sgt.BuildingBlocks;

namespace Sgt.Modules.Reporting.Domain;

public static class ReportingErrors
{
    public static readonly Error UnsupportedCurrency = new("Reporting.UnsupportedCurrency", "Desteklenen para birimleri: TRY, EUR, GBP, USD.");
    public static readonly Error InvalidAmount = new("Reporting.InvalidAmount", "Hedef tutarı sıfırdan büyük, en çok 100.000.000 ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error InvalidTargetKind = new("Reporting.InvalidTargetKind", "Geçersiz hedef türü veya dönemi.");
    public static readonly Error NoteRequired = new("Reporting.NoteRequired", "Açıklama zorunludur (en çok 1000 karakter).");
    public static readonly Error TargetNotFound = new("Reporting.TargetNotFound", "Hedef önerisi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error DuplicateKeyMismatch = new("Reporting.DuplicateKeyMismatch", "Bu istek anahtarı farklı bir öneri için kullanılmış.", ErrorKind.Conflict);
    public static readonly Error PendingProposalExists = new("Reporting.PendingProposalExists", "Aynı dönem, tür ve para birimi için karar bekleyen bir öneri var.", ErrorKind.Conflict);
    public static readonly Error DateOutOfRange = new("Reporting.DateOutOfRange", "Tarih bugünden ileri veya 92 günden eski olamaz.");
    public static readonly Error InvalidPage = new("Reporting.InvalidPage", "Sayfa ve sayfa boyutu geçersiz (sayfa ≥ 1, boyut 1–100).");
    public static readonly Error InvalidRange = new("Reporting.InvalidRange", "Tarih aralığı zorunludur: başlangıç ≤ bitiş, bitiş bugünden ileri değil, en çok 93 gün.");
    public static readonly Error ReportNotFound = new("Reporting.ReportNotFound", "Rapor bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ExportNotFound = new("Reporting.ExportNotFound", "Dışa aktarım işi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ExportNotReady = new("Reporting.ExportNotReady", "Dışa aktarım henüz hazır değil.", ErrorKind.Conflict);
    public static readonly Error ExportExpired = new("Reporting.ExportExpired", "Dışa aktarım dosyasının saklama süresi doldu; yeniden isteyin.", ErrorKind.NotFound);
    public static readonly Error ExportTooLarge = new("Reporting.ExportTooLarge", "Rapor 100.000 satırdan büyük; tarih aralığını daraltın.");
    public static readonly Error InvalidThreshold = new("Reporting.InvalidThreshold", "Eşik tutarı sıfırdan büyük, en çok 1.000.000.000 ve en çok 2 ondalıklı olmalı; para birimi tekrarlanamaz.");
    public static readonly Error InvalidTaxPercent = new("Reporting.InvalidTaxPercent", "Vergi oranı 0–100 arasında ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error InvalidTaxNumber = new("Reporting.InvalidTaxNumber", "Vergi numarası en çok 30 karakter olabilir.");
    public static readonly Error SettingsProposalNotFound = new("Reporting.SettingsProposalNotFound", "Ayar önerisi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PendingSettingsProposalExists = new("Reporting.PendingSettingsProposalExists", "Karar bekleyen bir resmi rapor ayar önerisi var.", ErrorKind.Conflict);
    public static readonly Error InvalidFormat = new("Reporting.InvalidFormat", "Biçim Csv, Xlsx veya Pdf olmalıdır.");
}
