using Sgt.BuildingBlocks;

namespace Sgt.Modules.Assistant.Domain;

public static class AssistantErrors
{
    public static readonly Error MessageRequired = new("Assistant.MessageRequired", "Mesaj boş olamaz ve en çok 2000 karakter olabilir.");
    public static readonly Error RateLimited = new("Assistant.RateLimited", "Çok sık mesaj gönderildi; biraz bekleyin.", ErrorKind.Conflict);
    public static readonly Error SessionNotFound = new("Assistant.SessionNotFound", "Oturum bulunamadı.", ErrorKind.NotFound);
    public static readonly Error SessionFull = new("Assistant.SessionFull", "Oturum dolu; yeni oturum başlatın.", ErrorKind.Conflict);
    public static readonly Error ModelUnavailable = new("Assistant.ModelUnavailable", "Asistan modeli şu an yanıt vermiyor.", ErrorKind.Conflict);
    public static readonly Error ProposalNotFound = new("Assistant.ProposalNotFound", "Öneri bulunamadı.", ErrorKind.NotFound);
    public static readonly Error UnknownActionKind = new("Assistant.UnknownActionKind", "Bu işlem türü asistanda desteklenmiyor.");
    public static readonly Error MoneyActionForbidden = new(
        "Assistant.MoneyActionForbidden", "Para hareketi asistandan yapılamaz; yalnız casino bilgisayarında ve insan onayıyla yapılır.", ErrorKind.Forbidden);
    public static readonly Error ProposalNotPending = new("Assistant.ProposalNotPending", "Öneri artık beklemede değil (onaylanmış, iptal edilmiş veya süresi dolmuş).", ErrorKind.Conflict);
    public static readonly Error ProposalExpired = new("Assistant.ProposalExpired", "Önerinin süresi doldu.", ErrorKind.Conflict);
    public static readonly Error NotProposer = new("Assistant.NotProposer", "Öneriyi yalnız isteyen kullanıcı onaylayabilir veya iptal edebilir.", ErrorKind.Forbidden);
    public static readonly Error InvalidActionParameters = new("Assistant.InvalidActionParameters", "İşlem parametreleri geçersiz.");
    public static readonly Error VoiceUnavailable = new("Assistant.VoiceUnavailable", "Sesli komut bu kurulumda etkin değil.");

    public static readonly Error StayNotFound = new("Assistant.StayRequestNotFound", "Konaklama talebi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidStay = new("Assistant.InvalidStayRequest", "Tarihler (çıkış girişten sonra, en çok 30 gece, geçmiş değil), kişi sayısı (1-10) veya not (en çok 500) geçersiz.");
    public static readonly Error PlayerNotFound = new("Assistant.PlayerNotFound", "Oyuncu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerRestricted = new("Assistant.PlayerRestricted", "Kısıtlı oyuncu için konaklama talebi açılamaz veya onaylanamaz.", ErrorKind.Forbidden);
    public static readonly Error DuplicateKeyMismatch = new("Assistant.DuplicateRequestMismatch", "Bu istek anahtarı farklı bir talep için kullanılmış.", ErrorKind.Conflict);
    public static readonly Error WorkItemNotFound = new("Assistant.WorkItemNotFound", "İş bulunamadı.", ErrorKind.NotFound);
    public static readonly Error WorkItemAlreadyDone = new("Assistant.WorkItemAlreadyDone", "İş zaten tamamlandı.", ErrorKind.Conflict);
}
