using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Domain;

public static class AccountingErrors
{
    public static readonly Error InvalidAccountCode = new("Accounting.InvalidAccountCode", "Hesap kodu rakamlardan oluşur; alt hesap nokta ile ayrılır (ör. 100.01).");
    public static readonly Error InvalidAccountName = new("Accounting.InvalidAccountName", "Hesap adı zorunludur (en çok 150 karakter).");
    public static readonly Error InvalidAccountKind = new("Accounting.InvalidAccountKind", "Hesap türü geçersiz.");
    public static readonly Error AccountExists = new("Accounting.AccountExists", "Bu hesap kodu zaten var.", ErrorKind.Conflict);
    public static readonly Error AccountNotFound = new("Accounting.AccountNotFound", "Hesap bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ParentAccountMissing = new("Accounting.ParentAccountMissing", "Alt hesabın üst hesabı tanımlı değil.");
    public static readonly Error ParentKindMismatch = new("Accounting.ParentKindMismatch", "Alt hesap, üst hesapla aynı türde olmalıdır.");
    public static readonly Error AccountInactive = new("Accounting.AccountInactive", "Hesap pasif; yeni kayıt yazılamaz.");

    public static readonly Error JournalNotFound = new("Accounting.JournalNotFound", "Yevmiye kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error TooFewLines = new("Accounting.TooFewLines", "Yevmiye kaydı en az 2 satır içermelidir.");
    public static readonly Error TooManyLines = new("Accounting.TooManyLines", "Yevmiye kaydı en çok 200 satır içerebilir.");
    public static readonly Error InvalidAmount = new("Accounting.InvalidAmount", "Tutar sıfırdan büyük olmalı ve en çok 2 ondalık hane içermelidir.");
    public static readonly Error UnsupportedCurrency = new("Accounting.UnsupportedCurrency", "Desteklenmeyen para birimi (TRY, EUR, GBP, USD).");
    public static readonly Error Unbalanced = new("Accounting.Unbalanced", "Her para biriminde borç toplamı alacak toplamına eşit olmalıdır.");
    public static readonly Error InvalidDescription = new("Accounting.InvalidDescription", "Açıklama zorunludur (en çok 500 karakter).");
    public static readonly Error InvalidSide = new("Accounting.InvalidSide", "Taraf Debit veya Credit olmalıdır.");
    public static readonly Error RateMissing = new("Accounting.RateMissing", "Bu para birimi için kur tanımlı değil.");
    public static readonly Error PeriodClosed = new("Accounting.PeriodClosed", "Kayıt tarihi kapatılmış bir döneme düşüyor.", ErrorKind.Conflict);
    public static readonly Error ReservedId = new("Accounting.ReservedId", "Bu kimlik biçimi sistem kayıtlarına ayrılmıştır; yeni bir kimlik üretin.");
    public static readonly Error IdConflict = new("Accounting.IdConflict", "Bu kimlikle farklı türde bir yevmiye zaten var.", ErrorKind.Conflict);
    public static readonly Error DuplicateRequestMismatch = new("Accounting.DuplicateRequestMismatch", "Aynı istek kimliği farklı içerikle kullanılmış.", ErrorKind.Conflict);

    public static readonly Error ReversalNotFound = new("Accounting.ReversalNotFound", "Ters kayıt talebi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error AlreadyReversed = new("Accounting.AlreadyReversed", "Bu yevmiye için ters kayıt talebi zaten var.", ErrorKind.Conflict);
    public static readonly Error CannotReverseReversal = new("Accounting.CannotReverseReversal", "Ters kayıt tekrar ters çevrilemez.");

    public static readonly Error PeriodAlreadyClosed = new("Accounting.PeriodAlreadyClosed", "Dönem zaten kapatılmış.", ErrorKind.Conflict);
    public static readonly Error PeriodNotClosed = new("Accounting.PeriodNotClosed", "Dönem kapalı değil (hiç kapatılmamış ya da zaten yeniden açılmış).", ErrorKind.Conflict);
    public static readonly Error PendingReopeningExists = new("Accounting.PendingReopeningExists", "Bu dönem için karar bekleyen bir yeniden açma talebi var.", ErrorKind.Conflict);
    public static readonly Error ReopeningNotFound = new("Accounting.ReopeningNotFound", "Dönem yeniden açma talebi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidPeriod = new("Accounting.InvalidPeriod", "Dönem (yıl 2000-2100, ay 1-12) geçersiz.");

    public static readonly Error UnknownSourceKey = new("Accounting.UnknownSourceKey", "Bilinmeyen kaynak anahtarı.");
    public static readonly Error InvalidTaxRate = new("Accounting.InvalidTaxRate", "Vergi oranı 0-100 arasında olmalı; oran varsa vergi hesabı da verilmelidir.");
    public static readonly Error MappingAccountsSame = new("Accounting.MappingAccountsSame", "Borç ve alacak hesabı farklı olmalıdır.");
    public static readonly Error PendingMappingExists = new("Accounting.PendingMappingExists", "Bu kaynak anahtarı için karar bekleyen bir öneri var.", ErrorKind.Conflict);
    public static readonly Error MappingProposalNotFound = new("Accounting.MappingProposalNotFound", "Eşleme önerisi bulunamadı.", ErrorKind.NotFound);

    public static readonly Error SuspenseNotFound = new("Accounting.SuspenseNotFound", "Askı kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidRange = new("Accounting.InvalidRange", "Tarih aralığı geçersiz (başlangıç bitişten sonra olamaz, en çok 5 yıl).");
    public static readonly Error InvalidPage = new("Accounting.InvalidPage", "Sayfa isteği geçersiz.");
}
