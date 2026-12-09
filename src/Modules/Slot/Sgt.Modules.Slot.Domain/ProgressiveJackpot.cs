using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

public enum ProgressiveLevel
{
    Mini,
    Minor,
    Major,
    Grand,
}

public enum ProgressiveMovementKind
{
    Contribution,
    Hit,
}

public static class ProgressiveErrors
{
    public const int MaxNoteLength = 500;

    public static readonly Error InvalidDefinition = new("Slot.Progressive.InvalidDefinition", "Kod 2-30 karakter (A-Z, 0-9, -), ad 1-100, seed >= 0, katkı oranı 0-100, tavan seed'den büyük olmalıdır.");
    public static readonly Error CodeTaken = new("Slot.Progressive.CodeTaken", "Bu jackpot kodu kullanımda.", ErrorKind.Conflict);
    public static readonly Error NotFound = new("Slot.Progressive.NotFound", "Progressive jackpot bulunamadı.", ErrorKind.NotFound);
    public static readonly Error Inactive = new("Slot.Progressive.Inactive", "Jackpot pasif.", ErrorKind.Conflict);
    public static readonly Error InvalidContribution = new("Slot.Progressive.InvalidContribution", "Katkı tabanı sıfırdan büyük, en çok 2 ondalıklı ve en çok 1.000.000.000 olmalıdır.");
    public static readonly Error DuplicateMismatch = new("Slot.Progressive.DuplicateRequestMismatch", "Bu istek kimliği farklı içerikle daha önce kullanıldı.", ErrorKind.Conflict);
    public static readonly Error HitNotFound = new("Slot.Progressive.HitNotFound", "Vuruş kaydı bulunamadı.", ErrorKind.NotFound);
    public static readonly Error HitAlreadyPending = new("Slot.Progressive.HitAlreadyPending", "Bu jackpot için bekleyen vuruş var.", ErrorKind.Conflict);
    public static readonly Error NothingToAward = new("Slot.Progressive.NothingToAward", "Bakiye seed'den büyük değil; ödül yok.", ErrorKind.Conflict);
    public static readonly Error AmountChanged = new("Slot.Progressive.AmountChanged", "Ödül tutarı istek anındaki tutarla uyuşmuyor; vuruşu yeniden isteyin.", ErrorKind.Conflict);
    public static readonly Error ContributionsFrozen = new("Slot.Progressive.ContributionsFrozen", "Bekleyen vuruş varken katkı alınmaz.", ErrorKind.Conflict);
    public static readonly Error ManualLimitExceeded = new("Slot.Progressive.ManualLimitExceeded", "Elle katkı tabanı istek başına 10.000'i aşamaz; büyük katkı doğrulanmış sayaç kaynağından gelmelidir.");
    public static readonly Error InvalidNote = new("Slot.Progressive.InvalidNote", "Not en çok 500 karakter olmalıdır.");
}

/// <summary>
/// Progressive jackpot seviyesi: bakiye yalnız append-only hareketle (katkı, vuruş) değişir. Vuruş dört göz onaylıdır;
/// onayda bakiye seed'e döner, ödül = bakiye − seed. Ödemenin kendisi handpay akışındadır.
/// </summary>
public sealed class ProgressiveJackpot
{
    /// <summary>Elle (doğrulanmamış) girilen katkı tabanının istek başına tavanı.</summary>
    public const decimal ManualContributionLimit = 10_000m;

    private ProgressiveJackpot(
        Guid id, TenantId tenantId, string code, string name, ProgressiveLevel level, string currency, decimal seed, decimal percent, decimal? ceiling,
        decimal balance, bool isActive, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Code = code;
        Name = name;
        Level = level;
        Currency = currency;
        Seed = seed;
        ContributionPercent = percent;
        Ceiling = ceiling;
        Balance = balance;
        IsActive = isActive;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public string Name { get; }

    public ProgressiveLevel Level { get; }

    public string Currency { get; }

    public decimal Seed { get; }

    public decimal ContributionPercent { get; }

    public decimal? Ceiling { get; }

    public decimal Balance { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public static Result<ProgressiveJackpot> Define(
        Guid id, TenantId tenantId, string? code, string? name, ProgressiveLevel level, string? currency, decimal seed, decimal percent, decimal? ceiling, DateTimeOffset now)
    {
        var c = (code ?? string.Empty).Trim().ToUpperInvariant();
        var n = (name ?? string.Empty).Trim();
        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (c.Length is < 2 or > 30 || !c.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch) || ch == '-')
            || n.Length is < 1 or > 100 || !Enum.IsDefined(level) || seed < 0 || decimal.Round(seed, 2) != seed
            || percent is < 0 or > 100 || decimal.Round(percent, 4) != percent
            || (ceiling is { } ce && (ce <= seed || decimal.Round(ce, 2) != ce)))
        {
            return ProgressiveErrors.InvalidDefinition;
        }

        return SupportedCurrencies.IsSupported(cur)
            ? new ProgressiveJackpot(id, tenantId, c, n, level, cur, seed, percent, ceiling, seed, true, now)
            : SlotErrors.UnsupportedCurrency;
    }

    public static ProgressiveJackpot Restore(
        Guid id, TenantId tenantId, string code, string name, ProgressiveLevel level, string currency, decimal seed, decimal percent, decimal? ceiling,
        decimal balance, bool isActive, DateTimeOffset createdAt) =>
        new(id, tenantId, code, name, level, currency, seed, percent, ceiling, balance, isActive, createdAt);

    public bool SameDefinition(string? code, string? name, ProgressiveLevel level, string? currency, decimal seed, decimal percent, decimal? ceiling)
    {
        var c = (code ?? string.Empty).Trim().ToUpperInvariant();
        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        return Code == c && Name == (name ?? string.Empty).Trim() && Level == level && Currency == cur && Seed == seed && ContributionPercent == percent && Ceiling == ceiling;
    }

    /// <summary>Katkı tutarı (2 ondalık, AwayFromZero); tavan varsa bakiyeyi tavanda tutar. Taban geçersizse hata.</summary>
    public Result<decimal> ComputeContribution(decimal contributionBase)
    {
        if (contributionBase <= 0 || contributionBase > 1_000_000_000m || decimal.Round(contributionBase, 2) != contributionBase)
        {
            return ProgressiveErrors.InvalidContribution;
        }

        var raw = decimal.Round(contributionBase * ContributionPercent / 100m, 2, MidpointRounding.AwayFromZero);
        return Ceiling is { } cap ? Math.Max(0m, Math.Min(raw, cap - Balance)) : raw;
    }

    public Result Contribute(decimal amount)
    {
        if (!IsActive)
        {
            return ProgressiveErrors.Inactive;
        }

        Balance += amount;
        return Result.Success();
    }

    /// <summary>Vuruşu uygular: ödül (bakiye − seed) döner, bakiye seed'e iner.</summary>
    public Result<decimal> ApplyHit()
    {
        if (!IsActive)
        {
            return ProgressiveErrors.Inactive;
        }

        var award = Balance - Seed;
        if (award <= 0)
        {
            return ProgressiveErrors.NothingToAward;
        }

        Balance = Seed;
        return award;
    }

    public bool SetActive(bool active)
    {
        if (IsActive == active)
        {
            return false;
        }

        IsActive = active;
        return true;
    }
}

/// <summary>Append-only bakiye hareketi. RequestId istemci idempotency anahtarıdır; Base yalnız katkıda dolu.</summary>
public sealed record ProgressiveMovement(
    Guid RequestId, TenantId TenantId, Guid JackpotId, ProgressiveMovementKind Kind, decimal Delta, decimal BalanceAfter, decimal? Base, AuditContext Audit, DateTimeOffset At);

/// <summary>Jackpot vuruşu: makine bildirir, başka yetkili onaylar (dört göz).</summary>
public sealed class ProgressiveHit
{
    private ProgressiveHit(Guid id, TenantId tenantId, Guid jackpotId, string assetNumber, string note, FourEyesDecision decision, decimal? awarded, decimal expectedAward, DateTimeOffset requestedAt, AuditContext requestAudit)
    {
        ExpectedAward = expectedAward;
        Id = id;
        TenantId = tenantId;
        JackpotId = jackpotId;
        AssetNumber = assetNumber;
        Note = note;
        Decision = decision;
        AwardedAmount = awarded;
        RequestedAt = requestedAt;
        RequestAudit = requestAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid JackpotId { get; }

    public string AssetNumber { get; }

    public string Note { get; }

    public FourEyesDecision Decision { get; }

    public decimal? AwardedAmount { get; private set; }

    /// <summary>İstek anında hesaplanan ödül (bakiye − seed); onayda aynı tutar beklenir.</summary>
    public decimal ExpectedAward { get; }

    public DateTimeOffset RequestedAt { get; }

    public AuditContext RequestAudit { get; }

    public static Result<ProgressiveHit> Request(Guid id, TenantId tenantId, Guid jackpotId, string assetNumber, string? note, decimal expectedAward, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var n = (note ?? string.Empty).Trim();
        return n.Length > ProgressiveErrors.MaxNoteLength
            ? ProgressiveErrors.InvalidNote
            : new ProgressiveHit(id, tenantId, jackpotId, assetNumber, n, FourEyesDecision.Request(audit.Actor), null, expectedAward, now, audit);
    }

    public static ProgressiveHit Restore(
        Guid id, TenantId tenantId, Guid jackpotId, string assetNumber, string note, FourEyesDecision decision, decimal? awarded, decimal expectedAward, DateTimeOffset requestedAt, AuditContext requestAudit) =>
        new(id, tenantId, jackpotId, assetNumber, note, decision, awarded, expectedAward, requestedAt, requestAudit);

    public bool SameRequest(Guid jackpotId, string assetNumber, string? note) =>
        JackpotId == jackpotId && AssetNumber == assetNumber && Note == (note ?? string.Empty).Trim();

    public Result Approve(UserId by, decimal awarded, DateTimeOffset at)
    {
        var decided = Decision.Decide(by, true, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        AwardedAmount = awarded;
        return Result.Success();
    }

    public Result Reject(UserId by, DateTimeOffset at) => Decision.Decide(by, false, at);
}
