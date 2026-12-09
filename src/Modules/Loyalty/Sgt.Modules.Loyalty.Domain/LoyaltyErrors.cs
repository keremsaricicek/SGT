using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Domain;

public static class LoyaltyErrors
{
    public static readonly Error InsufficientPoints = new("Loyalty.InsufficientPoints", "Puan bakiyesi yetersiz.", ErrorKind.Conflict);
    public static readonly Error InvalidPoints = new("Loyalty.InvalidPoints", "Puan geçersiz.");
    public static readonly Error DescriptionRequired = new("Loyalty.DescriptionRequired", "Açıklama zorunludur.");
    public static readonly Error FourEyesRequired = FourEyesDecision.SameUser;
    public static readonly Error AlreadyDecided = FourEyesDecision.AlreadyDecided;
    public static readonly Error RequestNotFound = new("Loyalty.RequestNotFound", "İstek bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerNotFound = new("Loyalty.PlayerNotFound", "Oyuncu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerRestricted = new("Loyalty.PlayerRestricted", "Kısıtlı oyuncu comp isteyemez.", ErrorKind.Forbidden);
    public static readonly Error InvalidRule = new("Loyalty.InvalidRule", "Puan oranı sıfırdan büyük ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error DuplicateRequestMismatch = new("Loyalty.DuplicateRequestMismatch", "Bu istek anahtarı farklı bir istek için kullanılmış.", ErrorKind.Conflict);

    public static readonly Error InvalidCompAmount = new("Loyalty.InvalidCompAmount", "Comp tutarı sıfırdan büyük ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error UnsupportedCurrency = new("Loyalty.UnsupportedCurrency", "Desteklenmeyen para birimi.");
    public static readonly Error CompAboveCeiling = new("Loyalty.CompAboveCeiling", "Comp tek işlem tavanını aşıyor.", ErrorKind.Forbidden);
    public static readonly Error CompDailyLimitExceeded = new("Loyalty.CompDailyLimitExceeded", "Günlük comp toplamı aşılıyor.", ErrorKind.Forbidden);
    public static readonly Error RateMissing = new("Loyalty.RateMissing", "Para birimi için kur yok; comp verilemez.", ErrorKind.Conflict);
    public static readonly Error CompNotFound = new("Loyalty.CompNotFound", "Comp bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidCompPolicy = new("Loyalty.InvalidCompPolicy", "Ayar tutarlı olmalı: 0 < eşik ≤ tavan ≤ günlük toplam, en çok 2 ondalık.");
    public static readonly Error ProposalNotFound = new("Loyalty.ProposalNotFound", "Öneri bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidCompKind = new("Loyalty.InvalidCompKind", "Geçersiz comp türü (Food, Room, Transport, Cashback, Cash).");
    public static readonly Error InvalidRuleSet = new("Loyalty.InvalidRuleSet", "Kural seti geçersiz: oran > 0 (2 ondalık), 1 ≤ en az ≤ en çok harcama, 0 < Gümüş < Altın < Platin, 0 ≤ ay ≤ 120.");
    public static readonly Error RuleProposalStale = new("Loyalty.RuleProposalStale", "Öneri verildikten sonra kural seti değişti; yeniden önerin.", ErrorKind.Conflict);
    public static readonly Error RedeemOutOfBounds = new("Loyalty.RedeemOutOfBounds", "Harcanan puan kural setinin sınırları dışında.");
    public static readonly Error ExpiryDateInFuture = new("Loyalty.ExpiryDateInFuture", "Son kullanma işi gelecek bir gün için çalıştırılamaz.");
}
