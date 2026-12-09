using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public static class FinanceErrors
{
    public static readonly Error InvalidShiftStatus = new("Finance.InvalidShiftStatus", "Vardiya durumu open, closed veya all olmalıdır.");
    public static readonly Error InvalidAmount = new("Finance.InvalidAmount", "Tutar sıfırdan büyük ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error InvalidOpeningAmount = new("Finance.InvalidOpeningAmount", "Açılış tutarı negatif olamaz ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error UnsupportedCurrency = new("Finance.UnsupportedCurrency", "Desteklenen para birimleri: TRY, EUR, GBP, USD.");
    public static readonly Error ForeignCurrencyRequired = new("Finance.ForeignCurrencyRequired", "Döviz işleminde yabancı para birimi gerekir.");
    public static readonly Error InsufficientDrawer = new("Finance.InsufficientDrawer", "Kasada bu işlem için yeterli nakit/çip yok.", ErrorKind.Conflict);
    public static readonly Error ShiftClosed = new("Finance.ShiftClosed", "Vardiya kapalı.", ErrorKind.Conflict);
    public static readonly Error NotShiftOwner = new("Finance.NotShiftOwner", "Vardiyayı yalnızca açan kasiyer işletir.", ErrorKind.Forbidden);
    public static readonly Error VarianceNoteRequired = new("Finance.VarianceNoteRequired", "Sayım farkı var; açıklama zorunludur.");
    public static readonly Error ShiftAlreadyOpen = new("Finance.ShiftAlreadyOpen", "Kasiyerin veya terminalin açık vardiyası var.", ErrorKind.Conflict);
    public static readonly Error ShiftNotFound = new("Finance.ShiftNotFound", "Vardiya bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerNotFound = new("Finance.PlayerNotFound", "Oyuncu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerRestricted = new("Finance.PlayerRestricted", "Oyuncu kısıtlı; işlem yapılamaz.", ErrorKind.Forbidden);
    public static readonly Error RateUnavailable = new("Finance.RateUnavailable", "Bu para birimi için geçerli kur yok.", ErrorKind.Conflict);
    public static readonly Error DuplicateKeyMismatch = new("Finance.DuplicateKeyMismatch", "Bu işlem anahtarı farklı bir işlem için kullanılmış.", ErrorKind.Conflict);
    public static readonly Error TransactionNotFound = new("Finance.TransactionNotFound", "İşlem bu vardiyada bulunamadı.", ErrorKind.NotFound);
    public static readonly Error AlreadyReversed = new("Finance.AlreadyReversed", "İşlem zaten ters çevrilmiş.", ErrorKind.Conflict);
    public static readonly Error CannotReverseReversal = new("Finance.CannotReverseReversal", "Ters kayıt ters çevrilemez.", ErrorKind.Conflict);
    public static readonly Error AdjustmentNoteRequired = new("Finance.AdjustmentNoteRequired", "Düzeltme için açıklama zorunludur.");
    public static readonly Error AdjustmentNotFound = new("Finance.AdjustmentNotFound", "Düzeltme isteği bulunamadı.", ErrorKind.NotFound);

    public static readonly Error LinesRequired = new("Finance.LinesRequired", "En az bir tutar satırı gerekir; aynı araç ve para birimi bir kez yazılır.");
    public static readonly Error NoteRequired = new("Finance.NoteRequired", "Gerekçe notu zorunludur (kişisel veri yazmayın).");
    public static readonly Error AmountAboveCeiling = new("Finance.AmountAboveCeiling", "Tutar tek işlem tavanını aşıyor.", ErrorKind.Conflict);
    public static readonly Error InsufficientVault = new("Finance.InsufficientVault", "Ana kasada bu işlem için yeterli stok yok.", ErrorKind.Conflict);
    public static readonly Error VaultOperationNotFound = new("Finance.VaultOperationNotFound", "Ana kasa işlemi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ShiftRequired = new("Finance.ShiftRequired", "Çekmece devri için vardiya gerekir.");
    public static readonly Error ShiftNotAllowed = new("Finance.ShiftNotAllowed", "Bu işlem türü vardiyaya bağlanamaz.");

    public static readonly Error TableInsufficient = new("Finance.TableInsufficient", "Masada bu kazanç için yeterli chip stoğu yok.", ErrorKind.Conflict);
    public static readonly Error MarkerChipsLocked = new("Finance.MarkerChipsLocked", "Açık marker borcu kadar chip/plak borç kapanmadan nakde çevrilemez.", ErrorKind.Conflict);
    public static readonly Error DrawerReturnNeedsOwner = new("Finance.DrawerReturnNeedsOwner", "Çekmece iadesinde vardiya sahibi isteyen veya onaylayan olmalıdır.", ErrorKind.Forbidden);
    public static readonly Error AccountInsufficient = new("Finance.AccountInsufficient", "Oyuncu hesabında bu işlem için yeterli bakiye yok.", ErrorKind.Conflict);
    public static readonly Error TableRequired = new("Finance.TableRequired", "Masa kodu zorunludur (en çok 20 karakter, kişisel veri yazmayın).");
    public static readonly Error InvalidInstrument = new("Finance.InvalidInstrument", "Bu işlem için araç geçersiz.");
    public static readonly Error AccountTransactionNotFound = new("Finance.AccountTransactionNotFound", "Hesap işlemi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error NotADiscount = new("Finance.NotADiscount", "Bu işlem bir discount değil.", ErrorKind.NotFound);

    public static readonly Error MarkerNotFound = new("Finance.MarkerNotFound", "Marker bulunamadı.", ErrorKind.NotFound);
    public static readonly Error MarkerNotOpen = new("Finance.MarkerNotOpen", "Marker açık değil (onaylanmamış, reddedilmiş veya kapanmış).", ErrorKind.Conflict);
    public static readonly Error InvalidDueDate = new("Finance.InvalidDueDate", "Vade yarından başlar ve tesis politikasındaki en uzun süreyi aşamaz.");
    public static readonly Error RepaymentExceedsOutstanding = new("Finance.RepaymentExceedsOutstanding", "Geri ödeme kalan borcu aşıyor.", ErrorKind.Conflict);
    public static readonly Error CryptoPurchaseNotFound = new("Finance.CryptoPurchaseNotFound", "Kripto kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error UnsupportedNetwork = new("Finance.UnsupportedNetwork", "Bu kripto ağı tesiste tanımlı değil.");
    public static readonly Error InvalidCryptoAmount = new("Finance.InvalidCryptoAmount", "Kripto miktarı ve kur sıfırdan büyük, en çok 8 ondalıklı olmalıdır.");
    public static readonly Error TxReferenceRequired = new("Finance.TxReferenceRequired", "İşlem (tx) referansı zorunludur (en çok 100 karakter).");
    public static readonly Error RateDeviation = new("Finance.RateDeviation", "İstenen kur piyasa (referans) kurundan izin verilen sapmayı aşıyor.", ErrorKind.Conflict);
    public static readonly Error DuplicateCryptoReference = new("Finance.DuplicateCryptoReference", "Bu ağ ve tx referansı daha önce kaydedilmiş.", ErrorKind.Conflict);

    public static readonly Error TryAmountMismatch = new("Finance.TryAmountMismatch", "TRY karşılığı, tutar x kur ile (2 ondalığa, sıfırdan uzağa yuvarlanmış) uyuşmuyor.");
    public static readonly Error NotAChipAdjustment = new("Finance.NotAChipAdjustment", "İşlem bir chip getirme/çekme değil.", ErrorKind.Conflict);
    public static readonly Error HandResultNotFound = new("Finance.HandResultNotFound", "Reddedilen el sonucu kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error HandResultNotRetryable = new("Finance.HandResultNotRetryable", "Bu el sonucu kalıcı olarak reddedildi; yeniden uygulanamaz.", ErrorKind.Conflict);
    public static readonly Error CashCompNotFound = new("Finance.CashCompNotFound", "Nakit comp ödeme kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error CashCompNotPayable = new("Finance.CashCompNotPayable", "Bu nakit comp bu durumda ödenemez (ödenmiş veya onay bekliyor).", ErrorKind.Conflict);
    public static readonly Error CashCompNotAwaiting = new("Finance.CashCompNotAwaiting", "Nakit comp ödemesi onay beklemiyor.", ErrorKind.Conflict);
    public static readonly Error CashCompNeedsApproval = new("Finance.CashCompNeedsApproval", "Bu tutar eşik üstünde; ikinci kişinin onayı gerekir.", ErrorKind.Conflict);
    public static readonly Error CashCompShiftMismatch = new("Finance.CashCompShiftMismatch", "Ödeme isteği başka bir vardiyada yapılmış.", ErrorKind.Conflict);
    public static readonly Error DailyPayoutLimit = new("Finance.DailyPayoutLimit", "Kasiyerin günlük nakit comp ödeme limiti aşılıyor.", ErrorKind.Conflict);
    public static readonly Error CannotReverseFbReceipt = new("Finance.CannotReverseFbReceipt", "F&B nakit tahsilatı ters çevrilemez.", ErrorKind.Conflict);
    public static readonly Error StaffPayoutNotFound = new("Finance.StaffPayoutNotFound", "Personel ödeme kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error StaffPayoutNotPending = new("Finance.StaffPayoutNotPending", "Personel ödemesi bekleyen durumda değil.", ErrorKind.Conflict);
    public static readonly Error StaffPayoutNeedsShift = new("Finance.StaffPayoutNeedsShift", "Nakit personel ödemesi için açık vardiya gerekir; banka ödemesinde vardiya verilmez.");
    public static readonly Error StaffPayoutBadMethod = new("Finance.StaffPayoutBadMethod", "Ödeme yöntemi Cash veya Bank olmalıdır.");

    public static readonly Error CannotReverseHotelCash = new("Finance.CannotReverseHotelCash", "Otel nakit tahsilatı/iadesi çekmeceden ters çevrilemez; düzeltme otel folio'sunda yapılır.", ErrorKind.Conflict);
    public static readonly Error CannotReversePromoCash = new("Finance.CannotReversePromoCash", "Turnuva nakit işlemi çekmeceden ters çevrilemez; düzeltme turnuva kaydında yapılır.", ErrorKind.Conflict);
    public static readonly Error PromoCashNotFound = new("Finance.PromoCashNotFound", "Promosyon/turnuva nakit hareketi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PromoCashNotPending = new("Finance.PromoCashNotPending", "Promosyon/turnuva nakit hareketi bekleyen durumda değil.", ErrorKind.Conflict);
    public static readonly Error PromoCashAboveCeiling = new("Finance.PromoCashAboveCeiling", "Promosyon/turnuva nakit tutarı tek işlem üst sınırını aşıyor.", ErrorKind.Validation);
    public static readonly Error PromoCashFeeNotApplied = new("Finance.PromoCashFeeNotApplied", "İade edilecek giriş ücreti henüz çekmeceye alınmamış ya da bulunamadı; önce tahsilat uygulanmalı.", ErrorKind.Conflict);
    public static readonly Error PromoCashSameActor = new("Finance.PromoCashSameActor", "Nakit çıkışını olayı başlatan kullanıcı uygulayamaz; farklı bir kasiyer gerekir (dört göz).", ErrorKind.Forbidden);
    public static readonly Error HotelCashNotFound = new("Finance.HotelCashNotFound", "Otel nakit hareketi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error HotelCashNotPending = new("Finance.HotelCashNotPending", "Otel nakit hareketi bekleyen durumda değil.", ErrorKind.Conflict);
    public static readonly Error FbCashNotFound = new("Finance.FbCashNotFound", "F&B nakit tahsilat kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error FbCashNotPending = new("Finance.FbCashNotPending", "F&B nakit tahsilatı bekleyen durumda değil.", ErrorKind.Conflict);
    public static readonly Error CannotReversePayout = new("Finance.CannotReversePayout", "Nakit comp ödemesi ters çevrilemez.", ErrorKind.Conflict);
    public static readonly Error SettingNotFound = new("Finance.SettingNotFound", "Ayar değişikliği isteği bulunamadı.", ErrorKind.NotFound);
    public static readonly Error SettingChanged = new("Finance.SettingChanged", "Ayar, istek yapıldıktan sonra değişti; güncel sürümle yeniden önerin.", ErrorKind.Conflict);
    public static readonly Error SettingNoteRequired = new("Finance.SettingNoteRequired", "Ayar değişikliği için gerekçe notu zorunludur (kişisel veri yazmayın).");

    public static readonly Error TableNotFound = new("Finance.TableNotFound", "Masa bulunamadı.", ErrorKind.NotFound);
    public static readonly Error TableInactive = new("Finance.TableInactive", "Masa pasif; chip hareketi yapılamaz.", ErrorKind.Conflict);
    public static readonly Error TableNotOpenForMovement = new("Finance.TableNotOpen", "Masa açık değil; fill/credit yalnız açık masada yapılır.", ErrorKind.Conflict);
    public static readonly Error TableCurrencyMismatch = new("Finance.TableCurrencyMismatch", "Tutar masanın para biriminde olmalıdır.");
    public static readonly Error TableInstrumentInvalid = new("Finance.TableInstrumentInvalid", "Fill/credit yalnız chip veya plak içerir; nakit olmaz.");
    public static readonly Error TableStockInsufficient = new("Finance.TableStockInsufficient", "Masa defter stoğu bu iade için yetersiz.", ErrorKind.Conflict);
    public static readonly Error DropCashOnly = new("Finance.DropCashOnly", "Drop sayımı yalnız nakit içerir.");
    public static readonly Error DropExpectedMismatch = new("Finance.DropExpectedMismatch", "Beklenen drop, sayılan para birimleriyle birebir aynı olmalı (sıfır veya pozitif).");
    public static readonly Error DropNotApproved = new("Finance.DropNotApproved", "Yalnız onaylı drop sayımı düzeltilebilir.", ErrorKind.Conflict);
    public static readonly Error DropAlreadyCorrected = new("Finance.DropAlreadyCorrected", "Bu drop sayımı için düzeltme zaten var.", ErrorKind.Conflict);
    public static readonly Error DropAlreadyCounted = new("Finance.DropAlreadyCounted", "Bu masa bu sayım oturumunda zaten sayılmış; düzeltme gerekiyorsa ters kayıt isteyin.", ErrorKind.Conflict);
    public static readonly Error DropSessionNotFound = new("Finance.DropSessionNotFound", "Sayım oturumu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error DropSessionClosed = new("Finance.DropSessionClosed", "Sayım oturumu kapalı.", ErrorKind.Conflict);
    public static readonly Error DropSessionAlreadyOpen = new("Finance.DropSessionAlreadyOpen", "Açık bir sayım oturumu var; önce onu kapatın.", ErrorKind.Conflict);
    public static readonly Error DropEntriesPending = new("Finance.DropEntriesPending", "Onay bekleyen sayım girişi var; oturum kapatılamaz.", ErrorKind.Conflict);

    public static Error InvalidSetting(string detail) => new("Finance.InvalidSetting", $"Ayar geçersiz: {detail}");
}
