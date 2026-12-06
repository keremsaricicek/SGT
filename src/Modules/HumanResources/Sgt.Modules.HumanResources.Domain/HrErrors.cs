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
    public static readonly Error AlreadyAnonymized = new("Hr.AlreadyAnonymized", "Personel zaten anonimleştirilmiş.", ErrorKind.Conflict);
    public static readonly Error AnonymizationNotAllowed = new("Hr.AnonymizationNotAllowed", "Yalnız işten çıkmış personel anonimleştirilebilir.", ErrorKind.Conflict);
    public static readonly Error RetentionNotElapsed = new("Hr.RetentionNotElapsed", "Yasal asgari saklama süresi dolmadı; personel anonimleştirilemez.", ErrorKind.Conflict);
    public static readonly Error RetentionNotConfigured = new("Hr.RetentionNotConfigured", "Anonimleştirme saklama süresi yapılandırılmamış (HumanResources:AnonymizationRetentionYears).", ErrorKind.Conflict);
    public static readonly Error AnonymizationNotFound = new("Hr.AnonymizationNotFound", "Anonimleştirme talebi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error AnonymizationExists = new("Hr.AnonymizationExists", "Bu personel için bekleyen bir anonimleştirme talebi var.", ErrorKind.Conflict);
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

    public static readonly Error InvalidShift = new("Hr.InvalidShift", "Vardiya süresi 15 dakika ile 16 saat arasında olmalı; alan etiketi zorunludur.");
    public static readonly Error ShiftOverlap = new("Hr.ShiftOverlap", "Personelin bu saatlerde çakışan vardiyası var.", ErrorKind.Conflict);
    public static readonly Error ShiftNotFound = new("Hr.ShiftNotFound", "Vardiya bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ShiftCancelled = new("Hr.ShiftCancelled", "Vardiya zaten iptal edilmiş.", ErrorKind.Conflict);
    public static readonly Error InvalidCardNumber = new("Hr.InvalidCardNumber", "Kart numarası 4-20 harf/rakam olmalıdır.");
    public static readonly Error CardInUse = new("Hr.CardInUse", "Bu kart numarası başka bir personele ait.", ErrorKind.Conflict);
    public static readonly Error CardNotRecognized = new("Hr.CardNotRecognized", "Kart tanınmadı veya iptal edilmiş.", ErrorKind.NotFound);
    public static readonly Error NoCardInput = new("Hr.NoCardInput", "Kart numarası verilmedi ve okuyucudan okunamadı.");
    public static readonly Error InvalidDirection = new("Hr.InvalidDirection", "Giriş/çıkış sırası bozulur: içerideyken tekrar giriş veya dışarıdayken çıkış yazılamaz.", ErrorKind.Conflict);
    public static readonly Error AttendanceInPast = new("Hr.AttendanceInPast", "Kayıt zamanı personelin son kaydından önce olamaz ve gelecekte olamaz.");
    public static readonly Error AttendanceNotFound = new("Hr.AttendanceNotFound", "Devam kaydı bulunamadı.", ErrorKind.NotFound);

    public static readonly Error InvalidLeave = new("Hr.InvalidLeave", "İzin türü ve tarih aralığı geçersiz (başlangıç bitişten sonra olamaz, en çok 366 gün).");
    public static readonly Error LeaveOverlap = new("Hr.LeaveOverlap", "Personelin bu tarihlerde bekleyen veya onaylı izni var.", ErrorKind.Conflict);
    public static readonly Error LeaveNotFound = new("Hr.LeaveNotFound", "İzin talebi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidOvertime = new("Hr.InvalidOvertime", "Fazla mesai 1-720 dakika olmalı ve gelecekte olamaz.");
    public static readonly Error OvertimeExists = new("Hr.OvertimeExists", "Bu gün için bekleyen veya onaylı fazla mesai var.", ErrorKind.Conflict);
    public static readonly Error OvertimeNotFound = new("Hr.OvertimeNotFound", "Fazla mesai talebi bulunamadı.", ErrorKind.NotFound);

    public static readonly Error RatesNotConfigured = new("Hr.RatesNotConfigured", "Onaylı bordro oranları yok; önce oranlar önerilip onaylanmalıdır.", ErrorKind.Conflict);
    public static readonly Error InvalidRates = new("Hr.InvalidRates", "Oranlar geçersiz (çarpan 1-5, yüzdeler 0-100, saat böleni 1-744, azami avans yüzdesi 0-100).");
    public static readonly Error PendingRatesExist = new("Hr.PendingRatesExist", "Karar bekleyen bir oran önerisi var.", ErrorKind.Conflict);
    public static readonly Error RatesNotFound = new("Hr.RatesNotFound", "Oran önerisi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error RatesChanged = new("Hr.RatesChanged", "Bordro oluşturulduktan sonra oranlar değişti; koşuyu reddedip yeniden oluşturun.", ErrorKind.Conflict);

    public static readonly Error InvalidAdvance = new("Hr.InvalidAdvance", "Avans geçersiz (tutar > 0 ve en çok 2 ondalık, taksit 1-24, dönem geçerli).");
    public static readonly Error AdvanceLimitExceeded = new("Hr.AdvanceLimitExceeded", "Avans, aylık brütün izin verilen yüzdesini aşıyor.", ErrorKind.Conflict);
    public static readonly Error NoContract = new("Hr.NoContract", "Personelin güncel sözleşmesi yok.", ErrorKind.Conflict);
    public static readonly Error AdvanceNotFound = new("Hr.AdvanceNotFound", "Avans bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidDeduction = new("Hr.InvalidDeduction", "Kesinti geçersiz (tutar > 0 ve en çok 2 ondalık, dönem, etiket zorunlu).");
    public static readonly Error DeductionNotFound = new("Hr.DeductionNotFound", "Kesinti bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidTronc = new("Hr.InvalidTronc", "Bahşiş havuzu geçersiz (toplam > 0, 1-200 katılımcı, ağırlıklar > 0, personel tekrarı yok).");
    public static readonly Error TroncNotFound = new("Hr.TroncNotFound", "Bahşiş havuzu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error TroncParticipantInactive = new("Hr.TroncParticipantInactive", "Bahşiş katılımcısı bulunamadı veya işten çıkmış.", ErrorKind.Conflict);

    public static readonly Error InvalidPayrollPeriod = new("Hr.InvalidPayrollPeriod", "Bordro dönemi geçersiz (yıl 2000-2100, ay 1-12, gelecekteki ay olamaz).");
    public static readonly Error PayrollRunExists = new("Hr.PayrollRunExists", "Bu dönem için bekleyen veya onaylı bordro var.", ErrorKind.Conflict);
    public static readonly Error PayrollEmpty = new("Hr.PayrollEmpty", "Bordroya girecek personel/kalem yok.", ErrorKind.Conflict);
    public static readonly Error PayrollTooLarge = new("Hr.PayrollTooLarge", "Bordro en çok 5000 satır içerebilir.", ErrorKind.Conflict);
    public static readonly Error PayrollRunNotFound = new("Hr.PayrollRunNotFound", "Bordro koşusu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PayrollNotApproved = new("Hr.PayrollNotApproved", "Yalnız onaylı bordro ödenebilir.", ErrorKind.Conflict);
    public static readonly Error PayerNotSeparate = new("Hr.PayerNotSeparate", "Bordroyu ödeyen kişi, bordroyu oluşturan ve onaylayandan farklı olmalıdır.", ErrorKind.Forbidden);
    public static readonly Error PayrollAlreadyPaid = new("Hr.PayrollAlreadyPaid", "Bordro zaten ödenmiş.", ErrorKind.Conflict);

    public static readonly Error PlayerNotFound = new("Hr.PlayerNotFound", "Oyuncu kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerAlreadyLinked = new("Hr.PlayerAlreadyLinked", "Bu oyuncu başka bir personele bağlı.", ErrorKind.Conflict);
    public static readonly Error InvalidBackgroundCheck = new("Hr.InvalidBackgroundCheck", "Geçmiş kontrolü geçersiz (tür, sonuç; geçerlilik bugünden önce olamaz; personel veya aday tam biri).");
    public static readonly Error BackgroundCheckNotFound = new("Hr.BackgroundCheckNotFound", "Geçmiş kontrolü bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidReason = new("Hr.InvalidReason", "Gerekçe 3-200 karakter olmalıdır (kişisel/sağlık verisi yazmayın).");
    public static readonly Error GamingBanExists = new("Hr.GamingBanExists", "Personelin etkin oyun yasağı zaten var.", ErrorKind.Conflict);
    public static readonly Error GamingBanNotFound = new("Hr.GamingBanNotFound", "Oyun yasağı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error GamingBanActive = new("Hr.GamingBanActive", "Etkin oyun yasağı varken oyuncu bağı değiştirilemez veya çözülemez; önce yasak dört gözle kaldırılmalıdır.", ErrorKind.Conflict);
    public static readonly Error AlreadyRemoved = new("Hr.AlreadyRemoved", "Kayıt zaten kaldırılmış.", ErrorKind.Conflict);
    public static readonly Error BlacklistExists = new("Hr.BlacklistExists", "Bu kimlik zaten kara listede.", ErrorKind.Conflict);
    public static readonly Error BlacklistNotFound = new("Hr.BlacklistNotFound", "Kara liste kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error Blacklisted = new("Hr.Blacklisted", "Bu kimlik personel kara listesinde; işe alınamaz.", ErrorKind.Conflict);
    public static readonly Error InvalidPerformance = new("Hr.InvalidPerformance", "Değerlendirme geçersiz (dönem başı <= sonu <= bugün, puan 1-5, yorum en çok 500).");
    public static readonly Error InvalidDiscipline = new("Hr.InvalidDiscipline", "Disiplin kaydı geçersiz (tür, tarih gelecekte olamaz, açıklama 3-500 karakter).");
    public static readonly Error InvalidCandidate = new("Hr.InvalidCandidate", "Aday geçersiz (ad, soyad, pozisyon zorunlu; iletişim en çok 100 karakter).");
    public static readonly Error CandidateNotFound = new("Hr.CandidateNotFound", "Aday bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidStageTransition = new("Hr.InvalidStageTransition", "Aday aşaması bu geçişe izin vermiyor.", ErrorKind.Conflict);
    public static readonly Error HireRequiresCommand = new("Hr.HireRequiresCommand", "Aday işe alma komutuyla işe alınır; aşama elle Hired yapılamaz.");
    public static readonly Error CandidateNotInOffer = new("Hr.CandidateNotInOffer", "Yalnız teklif aşamasındaki aday işe alınabilir.", ErrorKind.Conflict);

    public static readonly Error PayrollStaffChanged = new("Hr.PayrollStaffChanged", "Bordro oluşturulduktan sonra personel/sözleşme durumu değişti (işten çıkış, sözleşme veya brüt farkı); koşuyu reddedip yeniden oluşturun.", ErrorKind.Conflict);
    public static readonly Error CancellationNotFound = new("Hr.CancellationNotFound", "İptal talebi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ItemNotCancellable = new("Hr.ItemNotCancellable", "Kalem iptal edilemez: onaylı olmalı, açık bir bordro koşusuna bağlı olmamalı, kalan tutarı olmalı ve zaten iptal talebi bulunmamalıdır.", ErrorKind.Conflict);
    public static readonly Error CancellationStale = new("Hr.CancellationStale", "Kalem, iptal talebinden sonra değişti (bordroya bağlandı veya kalan tutar farklı); talebi reddedip yenisini açın.", ErrorKind.Conflict);
    public static readonly Error InvalidCancellation = new("Hr.InvalidCancellation", "İptal talebi geçersiz (tür Advance veya Deduction olmalı).");

    public static Error NegativeNet(string employeeNumber) => new("Hr.NegativeNet", $"Personel {employeeNumber} için net ücret negatif; avans/kesinti/oranları gözden geçirin.", ErrorKind.Conflict);
}
