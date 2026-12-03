using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Oyuncu hesabı (Spec 017): oyuncu başına nakit/plak/chip bakiyesi, para birimi bazında, asla negatif değil.
/// Bakiye, defter satırlarının türevidir; her işlemle birlikte güncellenir. Drawer satırları vardiya bakiyesine de yansır.
/// </summary>
public sealed class PlayerAccount
{
    public const int MaxTableCodeLength = 20;

    private readonly Dictionary<(Instrument Instrument, string Currency), decimal> _balances = [];

    private PlayerAccount(TenantId tenantId, Guid playerId)
    {
        TenantId = tenantId;
        PlayerId = playerId;
    }

    public TenantId TenantId { get; }

    public Guid PlayerId { get; }

    public IReadOnlyDictionary<(Instrument Instrument, string Currency), decimal> Balances => _balances;

    public static PlayerAccount Empty(TenantId tenantId, Guid playerId) => new(tenantId, playerId);

    public static PlayerAccount Restore(TenantId tenantId, Guid playerId, IEnumerable<DrawerAmount> balances)
    {
        var account = new PlayerAccount(tenantId, playerId);
        foreach (var b in balances)
        {
            account._balances[(b.Instrument, b.Currency)] = b.Amount;
        }

        return account;
    }

    public decimal Balance(Instrument instrument, string currency) =>
        _balances.TryGetValue((instrument, currency), out var amount) ? amount : 0m;

    /// <summary>Net kayıp: işlem akışından (buy-in − cash-out) masadaki chip ve plak düşülür; negatifse 0. Discount düşülmez.</summary>
    public decimal NetLoss(decimal flow, string currency) =>
        Math.Max(0m, flow - Balance(Instrument.Chips, currency) - Balance(Instrument.Plaque, currency));

    /// <summary>Oyuncu nakit verir; hesabına chip veya plak girer (KK1).</summary>
    public Result<PlayerAccountTransaction> BuyIn(
        Guid id, CashierShift shift, Instrument target, string currency, decimal amount, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(shift);
        if (target is not (Instrument.Chips or Instrument.Plaque))
        {
            return FinanceErrors.InvalidInstrument;
        }

        var valid = Validate(currency, amount, policy);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var c = valid.Value;
        return Post(id, AccountTransactionKind.BuyIn, target, c, amount, shift, null, audit, at,
        [
            new(AccountHolder.Outside, null, null, Instrument.Cash, c, -amount),
            new(AccountHolder.Drawer, shift.Id, null, Instrument.Cash, c, amount),
            new(AccountHolder.Drawer, shift.Id, null, target, c, -amount),
            new(AccountHolder.Player, null, null, target, c, amount),
        ]);
    }

    /// <summary>Oyuncu masada plağını bozdurur: plak düşer, chip girer; masa tersini yapar (KK2).</summary>
    public Result<PlayerAccountTransaction> ExchangePlaque(
        Guid id, string? tableCode, string currency, decimal amount, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        var table = NormalizeTable(tableCode);
        var valid = Validate(currency, amount, policy);
        if (table is null)
        {
            return FinanceErrors.TableRequired;
        }

        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var c = valid.Value;
        return Post(id, AccountTransactionKind.PlaqueExchange, Instrument.Plaque, c, amount, null, table, audit, at,
        [
            new(AccountHolder.Player, null, null, Instrument.Plaque, c, -amount),
            new(AccountHolder.Table, null, table, Instrument.Plaque, c, amount),
            new(AccountHolder.Table, null, table, Instrument.Chips, c, -amount),
            new(AccountHolder.Player, null, null, Instrument.Chips, c, amount),
        ]);
    }

    /// <summary>
    /// El sonucu (inspector): işaretli tutar; kazanç hesabı artırır, kayıp azaltır (KK3). Kazanç masa stoğunu aşamaz (masa eksiye düşmez);
    /// kullanıcının günlük kazanç toplamı eşiğe ulaşırsa işlem engellenmez, "Flagged" olayıyla işaretlenir.
    /// </summary>
    public Result<PlayerAccountTransaction> RecordHand(
        Guid id, string? tableCode, string currency, decimal delta, HandContext context, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(context);
        var table = NormalizeTable(tableCode);
        var valid = Validate(currency, Math.Abs(delta), policy);
        if (table is null)
        {
            return FinanceErrors.TableRequired;
        }

        if (valid.IsFailure || delta == 0m)
        {
            return valid.IsFailure ? valid.Error : FinanceErrors.InvalidAmount;
        }

        var c = valid.Value;
        if (delta > 0m && context.TableChips < delta)
        {
            return FinanceErrors.TableInsufficient;
        }

        var posted = Post(id, AccountTransactionKind.HandResult, Instrument.Chips, c, delta, null, table, audit, at,
        [
            new(AccountHolder.Player, null, null, Instrument.Chips, c, delta),
            new(AccountHolder.Table, null, table, Instrument.Chips, c, -delta),
        ]);
        if (posted.IsFailure)
        {
            return posted;
        }

        var reasons = new List<string>();
        if (delta > 0m && policy.IsHandWinFlagged(c, context.ActorWinsToday + delta))
        {
            reasons.Add($"HandResult günlük kazanç toplamı eşiğe ulaştı: {context.ActorWinsToday + delta} {c}");
        }

        if (policy.IsHandDeltaAboveBetMultiple(context.Bet, delta))
        {
            reasons.Add($"HandResult değişimi bahsin {policy.MaxHandMultiple} katını aşıyor: bahis {context.Bet} {c}, değişim {delta}");
        }

        if (reasons.Count > 0)
        {
            posted.Value.Flag(string.Join("; ", reasons), audit, at);
        }

        return posted;
    }

    /// <summary>
    /// Oyuncu hesabındaki değeri nakde çevirir (KK4). Chip/plak çekmeceye döner; nakit çekmeceden çıkar.
    /// openMarkerDebt: oyuncunun bu para birimindeki açık marker borcu. Marker chip'i borç kapanmadan nakde çevrilemez:
    /// chip/plak çıkışından sonra kalan chip+plak, açık borçtan az olamaz (borç chip/plak geri ödemesiyle düşer, o zaman kilit de küçülür).
    /// </summary>
    public Result<PlayerAccountTransaction> CashOut(
        Guid id, CashierShift shift, Instrument source, string currency, decimal amount, decimal openMarkerDebt, PlayerAccountPolicy policy, AuditContext audit,
        DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(shift);
        if (!Enum.IsDefined(source))
        {
            return FinanceErrors.InvalidInstrument;
        }

        var valid = Validate(currency, amount, policy);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var c = valid.Value;
        if (source != Instrument.Cash && openMarkerDebt > 0m && Balance(Instrument.Chips, c) + Balance(Instrument.Plaque, c) - amount < openMarkerDebt)
        {
            return FinanceErrors.MarkerChipsLocked;
        }

        var entries = new List<AccountLedgerEntry> { new(AccountHolder.Player, null, null, source, c, -amount) };
        entries.Add(source == Instrument.Cash
            ? new(AccountHolder.House, null, null, Instrument.Cash, c, amount)
            : new(AccountHolder.Drawer, shift.Id, null, source, c, amount));
        entries.Add(new(AccountHolder.Drawer, shift.Id, null, Instrument.Cash, c, -amount));
        entries.Add(new(AccountHolder.Outside, null, null, Instrument.Cash, c, amount));
        return Post(id, AccountTransactionKind.CashOut, source, c, amount, shift, null, audit, at, entries);
    }

    /// <summary>
    /// Discount isteği (KK5). lossBase: bu hesabın iş gününde net kaybı (<see cref="NetLoss"/>); granted: aynı gün verilmiş ve bekleyen
    /// discount toplamı. İzin verilen toplam = oran × net kayıp; istek kalanı aşamaz.
    /// Her zaman dört gözlüdür: karar <see cref="DecideDiscount"/> ile verilir.
    /// </summary>
    public Result<PlayerAccountTransaction> RequestDiscount(
        Guid id, string currency, decimal amount, string? note, decimal lossBase, decimal granted, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        var valid = Validate(currency, amount, policy);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (string.IsNullOrWhiteSpace(note))
        {
            return FinanceErrors.NoteRequired;
        }

        if (amount > policy.MaxDiscount(lossBase) - granted)
        {
            return FinanceErrors.AmountAboveCeiling;
        }

        return PlayerAccountTransaction.RequestDiscount(id, TenantId, PlayerId, valid.Value, amount, note.Trim(), policy.DiscountCeilingPercent, lossBase, audit, at);
    }

    public Result DecideDiscount(
        PlayerAccountTransaction discount, bool approve, decimal lossBase, decimal granted, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(discount);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        return discount.PlayerId != PlayerId || discount.TenantId != TenantId
            ? FinanceErrors.AccountTransactionNotFound
            : discount.DecideDiscount(this, approve, lossBase, granted, policy, audit, at);
    }

    /// <summary>
    /// Oyuncunun masaya chip getirmesi (+) / çekmesi (−) isteği (GamingFloor Adjustment, Finans denetimi F4). Her zaman dört gözlüdür: istek kayıt, değer ancak
    /// ikinci kişinin onayında deftere girer (<see cref="DecideChipAdjustment"/>). Chip eksiye düşemez; tavan |delta| için geçerlidir.
    /// </summary>
    public Result<PlayerAccountTransaction> RequestChipAdjustment(
        Guid id, string? tableCode, string currency, decimal delta, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var table = NormalizeTable(tableCode);
        var valid = Validate(currency, Math.Abs(delta), policy);
        if (table is null)
        {
            return FinanceErrors.TableRequired;
        }

        if (valid.IsFailure || delta == 0m)
        {
            return valid.IsFailure ? valid.Error : FinanceErrors.InvalidAmount;
        }

        return PlayerAccountTransaction.RequestChipAdjustment(id, TenantId, PlayerId, valid.Value, delta, $"Masa {table}", audit, at);
    }

    public Result DecideChipAdjustment(PlayerAccountTransaction adjustment, bool approve, PlayerAccountPolicy policy, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        return adjustment.PlayerId != PlayerId || adjustment.TenantId != TenantId
            ? FinanceErrors.AccountTransactionNotFound
            : adjustment.DecideChipAdjustment(this, approve, policy, audit, at);
    }

    internal void Apply(IEnumerable<AccountLedgerEntry> entries)
    {
        foreach (var e in entries.Where(e => e.Holder == AccountHolder.Player))
        {
            _balances[(e.Instrument, e.Currency)] = Balance(e.Instrument, e.Currency) + e.Amount;
        }
    }

    // Plan doğrulanır, sonra hesap ve çekmece birlikte uygulanır; hata varsa hiçbir şey değişmez.
    // ownerOnly=false: kararı veren müdür (marker/kripto onayı) vardiya sahibi değildir; istek anında sahiplik zaten doğrulanmıştır.
    internal Result<PlayerAccountTransaction> Post(
        Guid id, AccountTransactionKind kind, Instrument instrument, string currency, decimal amount, CashierShift? shift, string? table,
        AuditContext audit, DateTimeOffset at, List<AccountLedgerEntry> entries, bool ownerOnly = true)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (shift is not null && ownerOnly)
        {
            var operable = shift.CanOperate(audit);
            if (operable.IsFailure)
            {
                return operable.Error;
            }
        }

        if (entries.Where(e => e.Holder == AccountHolder.Player && e.Amount < 0).Any(e => Balance(e.Instrument, e.Currency) < -e.Amount))
        {
            return FinanceErrors.AccountInsufficient;
        }

        var drawer = entries.Where(e => e.Holder == AccountHolder.Drawer).Select(e => new CustodyEntry(id, e.Instrument, e.Currency, e.Amount)).ToList();
        if (drawer.Count > 0)
        {
            var check = shift!.CanApplyCustody(drawer);
            if (check.IsFailure)
            {
                return check.Error;
            }
        }

        var tx = PlayerAccountTransaction.Completed(id, TenantId, PlayerId, kind, instrument, currency, amount, shift?.Id, table, entries, audit, at);
        Apply(entries);
        if (drawer.Count > 0)
        {
            shift!.ApplyCustody(drawer);
        }

        return tx;
    }

    private static Result<string> Validate(string currency, decimal amount, PlayerAccountPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var c = currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!SupportedCurrencies.IsSupported(c))
        {
            return FinanceErrors.UnsupportedCurrency;
        }

        if (!CageAmounts.IsValidPositive(amount))
        {
            return FinanceErrors.InvalidAmount;
        }

        return policy.IsAboveCeiling(c, amount) ? FinanceErrors.AmountAboveCeiling : c;
    }

    private static string? NormalizeTable(string? tableCode)
    {
        var t = tableCode?.Trim().ToUpperInvariant();
        return string.IsNullOrEmpty(t) || t.Length > MaxTableCodeLength ? null : t;
    }
}
