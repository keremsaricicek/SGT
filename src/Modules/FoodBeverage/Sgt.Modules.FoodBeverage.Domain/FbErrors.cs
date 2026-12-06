using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Domain;

public static class FbErrors
{
    public static readonly Error DuplicateRequestMismatch = new("FoodBeverage.DuplicateRequestMismatch", "Bu istek anahtarı farklı bir istek için kullanılmış.", ErrorKind.Conflict);
    public static readonly Error NameRequired = new("FoodBeverage.NameRequired", "Ad zorunludur (en çok 100 karakter).");
    public static readonly Error CodeTaken = new("FoodBeverage.CodeTaken", "Bu kod kullanılıyor.", ErrorKind.Conflict);
    public static readonly Error InvalidOutletKind = new("FoodBeverage.InvalidOutletKind", "Geçersiz yer türü (CasinoBar, Restaurant).");
    public static readonly Error OutletNotFound = new("FoodBeverage.OutletNotFound", "Yer bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ItemNotFound = new("FoodBeverage.ItemNotFound", "Ürün bulunamadı.", ErrorKind.NotFound);
    public static readonly Error ItemInactive = new("FoodBeverage.ItemInactive", "Ürün pasif; satılamaz.", ErrorKind.Conflict);
    public static readonly Error UnsupportedCurrency = new("FoodBeverage.UnsupportedCurrency", "Desteklenmeyen para birimi.");
    public static readonly Error InvalidPrice = new("FoodBeverage.InvalidPrice", "Fiyat sıfırdan büyük ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error InvalidTaxRate = new("FoodBeverage.InvalidTaxRate", "Vergi oranı 0–100 arasında ve en çok 2 ondalıklı olmalıdır.");
    public static readonly Error TabNotFound = new("FoodBeverage.TabNotFound", "Adisyon bulunamadı.", ErrorKind.NotFound);
    public static readonly Error TabClosed = new("FoodBeverage.TabClosed", "Adisyon kapalı.", ErrorKind.Conflict);
    public static readonly Error TabAlreadyClosed = new("FoodBeverage.TabAlreadyClosed", "Adisyon zaten farklı ödemelerle kapatılmış.", ErrorKind.Conflict);
    public static readonly Error CurrencyMismatch = new("FoodBeverage.CurrencyMismatch", "Kalemin para birimi adisyonunkiyle aynı olmalıdır.");
    public static readonly Error InvalidQuantity = new("FoodBeverage.InvalidQuantity", "Adet 1–999 arasında olmalıdır.");
    public static readonly Error PlaceRequired = new("FoodBeverage.PlaceRequired", "Masa/yer etiketi zorunludur (en çok 50 karakter).");
    public static readonly Error LineNotFound = new("FoodBeverage.LineNotFound", "Kalem bulunamadı.", ErrorKind.NotFound);
    public static readonly Error LineNotVoidable = new("FoodBeverage.LineNotVoidable", "Bu kalem iptal edilemez (ters kayıt, zaten iptal edilmiş veya bekleyen istek var).", ErrorKind.Conflict);
    public static readonly Error VoidRequestNotFound = new("FoodBeverage.VoidRequestNotFound", "İptal isteği bulunamadı.", ErrorKind.NotFound);
    public static readonly Error NoteRequired = new("FoodBeverage.NoteRequired", "Açıklama zorunludur (en çok 500 karakter).");
    public static readonly Error VoidPending = new("FoodBeverage.VoidPending", "Bekleyen iptal isteği varken adisyon kapatılamaz.", ErrorKind.Conflict);
    public static readonly Error PaymentMismatch = new("FoodBeverage.PaymentMismatch", "Ödemelerin toplamı adisyon toplamına eşit olmalıdır.");
    public static readonly Error InvalidPayment = new("FoodBeverage.InvalidPayment", "Ödeme geçersiz: tutar > 0 (en çok 2 ondalık), comp için oyuncu, oda hesabı için referans gerekir.");
    public static readonly Error TabNotClosed = new("FoodBeverage.TabNotClosed", "Düzeltme yalnız kapalı adisyonda yapılır; açık adisyonda kalem iptali kullanılır.", ErrorKind.Conflict);
    public static readonly Error PaymentNotFound = new("FoodBeverage.PaymentNotFound", "Ödeme bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PaymentNotCorrectable = new("FoodBeverage.PaymentNotCorrectable", "Bu ödeme türü burada düzeltilemez: nakit iadesi kasa/vardiya akışından, oda hesabı otel folio düzeltmesinden yapılır.", ErrorKind.Conflict);
    public static readonly Error CorrectionExists = new("FoodBeverage.CorrectionExists", "Bu ödeme için bekleyen ya da onaylanmış bir düzeltme zaten var.", ErrorKind.Conflict);
    public static readonly Error CorrectionNotFound = new("FoodBeverage.CorrectionNotFound", "Düzeltme talebi bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerNotFound = new("FoodBeverage.PlayerNotFound", "Oyuncu bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PlayerRestricted = new("FoodBeverage.PlayerRestricted", "Kısıtlı oyuncu comp ile ödeme yapamaz.", ErrorKind.Forbidden);
    public static readonly Error CompInsufficient = new("FoodBeverage.CompInsufficient", "Oyuncunun yemek/içecek comp hakkı yetersiz.", ErrorKind.Conflict);
    public static readonly Error StockItemNotFound = new("FoodBeverage.StockItemNotFound", "Malzeme bulunamadı.", ErrorKind.NotFound);
    public static readonly Error InvalidStockQuantity = new("FoodBeverage.InvalidStockQuantity", "Miktar geçersiz (en çok 3 ondalık; hareket için > 0, sayım için ≥ 0).");
    public static readonly Error InsufficientStock = new("FoodBeverage.InsufficientStock", "Stok bakiyesi yetersiz.", ErrorKind.Conflict);
    public static readonly Error InvalidRecipe = new("FoodBeverage.InvalidRecipe", "Reçete geçersiz: en az bir malzeme, tekrarsız, miktar > 0.");
}
