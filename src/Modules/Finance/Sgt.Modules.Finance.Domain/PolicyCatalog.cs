using System.Text.Json;
using System.Text.Json.Serialization;
using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>Tesis ayarı kapsamı (Spec 019 KK4): her kapsam bir politika belgesidir.</summary>
public enum FacilityPolicyScope
{
    Vault,
    PlayerAccount,
    Marker,
    Crypto,
    CompPayout,
}

/// <summary>Politika kaydı kendi geçerliliğini bilir (tavan > 0, yüzde 0–100 vb.); ayar değişikliği geçersizse reddedilir.</summary>
public interface IValidatablePolicy
{
    Result Validate();
}

/// <summary>Politika belgesinin JSON biçimi: bilinmeyen alan reddedilir (yazım hatası sessizce yutulmaz).</summary>
public static class PolicyJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        Converters = { new StringSetConverter() },
    };

    public static T? Parse<T>(string json)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string Write<T>(T policy) => JsonSerializer.Serialize(policy, Options);
}

/// <summary>Bir kapsamın belge biçimi, varsayılanı ve doğrulaması (strateji).</summary>
public interface IPolicyDefinition
{
    FacilityPolicyScope Scope { get; }

    /// <summary>Güvenli sabit varsayılan (ayar yokken geçerli).</summary>
    string DefaultDocument { get; }

    /// <summary>Belgeyi çözer ve doğrular; geçerliyse kanonik (normalleştirilmiş) JSON'u döner.</summary>
    Result<string> Normalize(string json);
}

public sealed class PolicyDefinition<T>(FacilityPolicyScope scope, T defaultPolicy) : IPolicyDefinition
    where T : class, IValidatablePolicy
{
    public FacilityPolicyScope Scope => scope;

    public string DefaultDocument => PolicyJson.Write(defaultPolicy);

    public Result<string> Normalize(string json)
    {
        var policy = PolicyJson.Parse<T>(json ?? string.Empty);
        if (policy is null)
        {
            return FinanceErrors.InvalidSetting("Belge çözülemedi: alanlar eksik, bilinmeyen veya yanlış türde.");
        }

        var valid = policy.Validate();
        return valid.IsFailure ? valid.Error : PolicyJson.Write(policy);
    }
}

public static class PolicyCatalog
{
    private static readonly IReadOnlyDictionary<FacilityPolicyScope, IPolicyDefinition> Definitions = new IPolicyDefinition[]
    {
        new PolicyDefinition<VaultPolicy>(FacilityPolicyScope.Vault, VaultPolicy.Default),
        new PolicyDefinition<PlayerAccountPolicy>(FacilityPolicyScope.PlayerAccount, PlayerAccountPolicy.Default),
        new PolicyDefinition<MarkerPolicy>(FacilityPolicyScope.Marker, MarkerPolicy.Default),
        new PolicyDefinition<CryptoPolicy>(FacilityPolicyScope.Crypto, CryptoPolicy.Default),
        new PolicyDefinition<CompPayoutPolicy>(FacilityPolicyScope.CompPayout, CompPayoutPolicy.Default),
    }.ToDictionary(d => d.Scope);

    public static IReadOnlyCollection<IPolicyDefinition> All => Definitions.Values.ToList();

    public static IPolicyDefinition For(FacilityPolicyScope scope) => Definitions[scope];
}

/// <summary>Politika doğrulama yardımcıları: para birimi başına tutarlar eksiksiz ve geçerli olmalı.</summary>
internal static class PolicyChecks
{
    /// <summary>Ayarlanabilir tutar/eşik/limit üst sınırı (TRY karşılığı); aşırı büyük değer fiilen "sınırsız" sayılır, onaylanamaz.</summary>
    public const decimal MaxAmount = 1_000_000_000m;

    public static Result Amounts(IReadOnlyDictionary<string, decimal>? values, string name, bool allowZero)
    {
        if (values is null || values.Count != SupportedCurrencies.All.Count || SupportedCurrencies.All.Any(c => !values.ContainsKey(c)))
        {
            return FinanceErrors.InvalidSetting($"{name}: TRY, EUR, GBP ve USD için birer değer gerekir.");
        }

        return values.Values.Any(v => v < 0m || v > MaxAmount || (!allowZero && v == 0m) || decimal.Round(v, 2) != v)
            ? FinanceErrors.InvalidSetting($"{name}: değerler {(allowZero ? "negatif olmayan" : "sıfırdan büyük")}, en çok {MaxAmount:N0} ve en çok 2 ondalıklı olmalıdır.")
            : Result.Success();
    }
}

/// <summary>IReadOnlySet&lt;string&gt; (ağ kodları) JSON dizisi olarak okunur/yazılır; sıra kararlıdır (sıralı).</summary>
internal sealed class StringSetConverter : JsonConverter<IReadOnlySet<string>>
{
    public override IReadOnlySet<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<string[]>(ref reader, options)?.ToHashSet(StringComparer.Ordinal);

    public override void Write(Utf8JsonWriter writer, IReadOnlySet<string> value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Order(StringComparer.Ordinal).ToArray(), options);
}
