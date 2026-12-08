using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Domain;

public static class TournamentErrors
{
    public static readonly Error Invalid = new("Loyalty.Tournament.Invalid", "Ad 1-100, giriş ücreti >= 0 (2 ondalık), katılımcı 2-1000, ödül yüzdeleri 1-10 adet, her biri > 0 ve toplamı <= 100 olmalıdır.");
    public static readonly Error NotFound = new("Loyalty.Tournament.NotFound", "Turnuva bulunamadı.", ErrorKind.NotFound);
    public static readonly Error WrongState = new("Loyalty.Tournament.WrongState", "Bu işlem turnuvanın mevcut durumunda yapılamaz.", ErrorKind.Conflict);
    public static readonly Error Full = new("Loyalty.Tournament.Full", "Turnuva dolu.", ErrorKind.Conflict);
    public static readonly Error AlreadyRegistered = new("Loyalty.Tournament.AlreadyRegistered", "Oyuncu zaten kayıtlı.", ErrorKind.Conflict);
    public static readonly Error NotRegistered = new("Loyalty.Tournament.NotRegistered", "Oyuncu bu turnuvada kayıtlı değil.", ErrorKind.NotFound);
    public static readonly Error TooFewPlayers = new("Loyalty.Tournament.TooFewPlayers", "Başlamak için en az 2 kayıtlı oyuncu gerekir.", ErrorKind.Conflict);
    public static readonly Error InvalidScore = new("Loyalty.Tournament.InvalidScore", "Puan 0 ile 1.000.000.000 arasında, en çok 2 ondalıklı olmalıdır.");
}

public enum TournamentStatus
{
    Registration,
    Running,
    FinishPending,
    Finished,
}

/// <summary>Kayıt: RegistrationId istemci idempotency anahtarıdır. Score yalnız Running'de girilir.</summary>
public sealed class TournamentEntry
{
    public TournamentEntry(Guid registrationId, Guid playerId, DateTimeOffset registeredAt, DateTimeOffset? withdrawnAt = null, decimal? score = null)
    {
        RegistrationId = registrationId;
        PlayerId = playerId;
        RegisteredAt = registeredAt;
        WithdrawnAt = withdrawnAt;
        Score = score;
    }

    public Guid RegistrationId { get; }

    public Guid PlayerId { get; }

    public DateTimeOffset RegisteredAt { get; }

    public DateTimeOffset? WithdrawnAt { get; internal set; }

    public decimal? Score { get; internal set; }

    public bool IsActive => WithdrawnAt is null;
}

public sealed record TournamentPrize(int Place, Guid PlayerId, decimal Amount);

public sealed record Standing(int Place, Guid PlayerId, decimal Score);

/// <summary>
/// Turnuva: Registration → Running → FinishPending → Finished. Ödül havuzu = aktif kayıt × giriş ücreti; ödüller yüzdeyle ToZero yuvarlanır
/// (toplam havuzu aşamaz). Bitiş dört göz onaylıdır; FinishPending'de kayıt ve puan donar, böylece onaylanan tutar istek anındakiyle aynıdır.
/// </summary>
public sealed class Tournament
{
    private readonly List<TournamentEntry> _entries;
    private readonly List<TournamentPrize> _prizes;

    private Tournament(
        Guid id, TenantId tenantId, string name, Money entryFee, int maxPlayers, IReadOnlyList<decimal> prizePercents, TournamentStatus status, FourEyesDecision? finish,
        IEnumerable<TournamentEntry> entries, IEnumerable<TournamentPrize> prizes, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        EntryFee = entryFee;
        MaxPlayers = maxPlayers;
        PrizePercents = prizePercents;
        Status = status;
        Finish = finish;
        _entries = entries.ToList();
        _prizes = prizes.ToList();
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; }

    public Money EntryFee { get; }

    public int MaxPlayers { get; }

    public IReadOnlyList<decimal> PrizePercents { get; }

    public TournamentStatus Status { get; private set; }

    /// <summary>Bitiş isteği/kararı; FinishPending ve Finished'te dolu.</summary>
    public FourEyesDecision? Finish { get; private set; }

    public IReadOnlyList<TournamentEntry> Entries => _entries;

    public IReadOnlyList<TournamentPrize> Prizes => _prizes;

    public DateTimeOffset CreatedAt { get; }

    public int ActiveCount => _entries.Count(e => e.IsActive);

    public Money PrizePool => Money.Of(EntryFee.Amount * ActiveCount, EntryFee.Currency);

    public static Result<Tournament> Define(
        Guid id, TenantId tenantId, string? name, decimal entryFee, string? currency, int maxPlayers, IReadOnlyList<decimal>? prizePercents, DateTimeOffset now)
    {
        var n = (name ?? string.Empty).Trim();
        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        var pct = prizePercents ?? [];
        if (n.Length is < 1 or > 100 || entryFee < 0 || decimal.Round(entryFee, 2) != entryFee || entryFee > 1_000_000m || maxPlayers is < 2 or > 1000
            || pct.Count is < 1 or > 10 || pct.Any(p => p <= 0 || decimal.Round(p, 2) != p) || pct.Sum() > 100)
        {
            return TournamentErrors.Invalid;
        }

        return SupportedCurrencies.IsSupported(cur)
            ? new Tournament(id, tenantId, n, Money.Of(entryFee, cur), maxPlayers, pct.ToList(), TournamentStatus.Registration, null, [], [], now)
            : LoyaltyErrors.UnsupportedCurrency;
    }

    public static Tournament Restore(
        Guid id, TenantId tenantId, string name, Money entryFee, int maxPlayers, IReadOnlyList<decimal> prizePercents, TournamentStatus status, FourEyesDecision? finish,
        IEnumerable<TournamentEntry> entries, IEnumerable<TournamentPrize> prizes, DateTimeOffset createdAt) =>
        new(id, tenantId, name, entryFee, maxPlayers, prizePercents, status, finish, entries, prizes, createdAt);

    public bool SameDefinition(string? name, decimal entryFee, string? currency, int maxPlayers, IReadOnlyList<decimal>? percents)
    {
        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        return Name == (name ?? string.Empty).Trim() && EntryFee.Amount == entryFee && EntryFee.Currency == cur && MaxPlayers == maxPlayers && PrizePercents.SequenceEqual(percents ?? []);
    }

    public TournamentEntry? FindEntry(Guid registrationId) => _entries.FirstOrDefault(e => e.RegistrationId == registrationId);

    public TournamentEntry? ActiveEntryOf(Guid playerId) => _entries.FirstOrDefault(e => e.PlayerId == playerId && e.IsActive);

    public Result<TournamentEntry> Register(Guid registrationId, Guid playerId, DateTimeOffset now)
    {
        if (Status != TournamentStatus.Registration)
        {
            return TournamentErrors.WrongState;
        }

        if (ActiveEntryOf(playerId) is not null)
        {
            return TournamentErrors.AlreadyRegistered;
        }

        if (ActiveCount >= MaxPlayers)
        {
            return TournamentErrors.Full;
        }

        var entry = new TournamentEntry(registrationId, playerId, now);
        _entries.Add(entry);
        return entry;
    }

    public Result<TournamentEntry> Withdraw(Guid playerId, DateTimeOffset now)
    {
        if (Status != TournamentStatus.Registration)
        {
            return TournamentErrors.WrongState;
        }

        var entry = ActiveEntryOf(playerId);
        if (entry is null)
        {
            return TournamentErrors.NotRegistered;
        }

        entry.WithdrawnAt = now;
        return entry;
    }

    public Result Start()
    {
        if (Status != TournamentStatus.Registration)
        {
            return TournamentErrors.WrongState;
        }

        if (ActiveCount < 2)
        {
            return TournamentErrors.TooFewPlayers;
        }

        Status = TournamentStatus.Running;
        return Result.Success();
    }

    public Result SetScore(Guid playerId, decimal score)
    {
        if (Status != TournamentStatus.Running)
        {
            return TournamentErrors.WrongState;
        }

        if (score is < 0 or > 1_000_000_000m || decimal.Round(score, 2) != score)
        {
            return TournamentErrors.InvalidScore;
        }

        var entry = ActiveEntryOf(playerId);
        if (entry is null)
        {
            return TournamentErrors.NotRegistered;
        }

        entry.Score = score;
        return Result.Success();
    }

    /// <summary>Puana göre azalan; eşitlikte kayıt sırası (önce kayıt olan öne). Puanı girilmemiş 0 sayılır.</summary>
    public IReadOnlyList<Standing> Standings() =>
        _entries.Where(e => e.IsActive).OrderByDescending(e => e.Score ?? 0m).ThenBy(e => e.RegisteredAt).ThenBy(e => e.RegistrationId)
            .Select((e, i) => new Standing(i + 1, e.PlayerId, e.Score ?? 0m)).ToList();

    public Result RequestFinish(UserId by)
    {
        if (Status != TournamentStatus.Running)
        {
            return TournamentErrors.WrongState;
        }

        Finish = FourEyesDecision.Request(by);
        Status = TournamentStatus.FinishPending;
        return Result.Success();
    }

    /// <summary>Dört göz: isteyen onaylayamaz. Onayda ödüller hesaplanır; redde turnuva Running'e döner.</summary>
    public Result<IReadOnlyList<TournamentPrize>> DecideFinish(UserId by, bool approve, DateTimeOffset at)
    {
        if (Status != TournamentStatus.FinishPending || Finish is null)
        {
            return TournamentErrors.WrongState;
        }

        var decided = Finish.Decide(by, approve, at);
        if (decided.IsFailure)
        {
            return decided.Error;
        }

        if (!approve)
        {
            Finish = null;
            Status = TournamentStatus.Running;
            return Array.Empty<TournamentPrize>();
        }

        var pool = PrizePool.Amount;
        var standings = Standings();
        for (var i = 0; i < PrizePercents.Count && i < standings.Count; i++)
        {
            var amount = decimal.Round(pool * PrizePercents[i] / 100m, 2, MidpointRounding.ToZero);
            if (amount > 0)
            {
                _prizes.Add(new TournamentPrize(standings[i].Place, standings[i].PlayerId, amount));
            }
        }

        Status = TournamentStatus.Finished;
        return _prizes.ToList();
    }
}
