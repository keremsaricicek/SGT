using Sgt.BuildingBlocks;

namespace Sgt.Modules.Configuration.Domain;

public static class ConfigurationErrors
{
    public static readonly Error UnsupportedCurrency =
        new("Configuration.UnsupportedCurrency", "Desteklenen para birimleri: TRY, EUR, GBP, USD.");

    public static readonly Error BaseCurrencyHasNoRate =
        new("Configuration.BaseCurrencyHasNoRate", "Ana para birimi (TRY) için kur girilmez.");

    public static readonly Error RateMustBePositive =
        new("Configuration.RateMustBePositive", "Kur sıfırdan büyük olmalıdır.");

    public static readonly Error BuyAboveSell =
        new("Configuration.BuyAboveSell", "Alış kuru satış kurundan büyük olamaz.");

    public static readonly Error TooManyDecimals =
        new("Configuration.TooManyDecimals", "Kur en çok 6 ondalık basamak içerebilir.");

    public static readonly Error InvalidMarkerCode =
        new("Configuration.InvalidMarkerCode", "İşaret kodu 2-50 karakter (büyük harf, rakam, _) olmalıdır.");

    public static readonly Error MarkerAlreadySet =
        new("Configuration.MarkerAlreadySet", "Bu işaret bu tenant'ta zaten konmuş.", ErrorKind.Conflict);

    public static readonly Error UnknownCodeList =
        new("Configuration.UnknownCodeList", "Bilinmeyen kod listesi.");

    public static readonly Error InvalidEntryCode =
        new("Configuration.InvalidEntryCode", "Kod 2-50 karakter (büyük harf, rakam, _) olmalıdır.");

    public static readonly Error InvalidEntryName =
        new("Configuration.InvalidEntryName", "Türkçe ve İngilizce ad 1-100 karakter, sıra 0-10000 olmalıdır.");

    public static readonly Error CodeEntryExists =
        new("Configuration.CodeEntryExists", "Bu kod listede zaten var (farklı ad/sıra ile); düzenleme ucunu kullanın.", ErrorKind.Conflict);

    public static readonly Error CodeEntryNotFound =
        new("Configuration.CodeEntryNotFound", "Kod listesi kaydı bulunamadı.", ErrorKind.NotFound);
}
