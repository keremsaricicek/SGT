using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

public sealed partial class FinanceDbContext
{
    internal DbSet<PlayerAccountBalanceRow> PlayerBalances => Set<PlayerAccountBalanceRow>();

    internal DbSet<PlayerAccountTransactionRow> PlayerTransactions => Set<PlayerAccountTransactionRow>();

    // Oyuncu hesabı (Spec 017). Defter append-only, başlıkta karardan sonra alan değişmez; kurallar migration'daki tetikleyicilerde.
    private static void ConfigurePlayerAccounts(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlayerAccountBalanceRow>(e =>
        {
            e.ToTable("player_account_balances", t =>
            {
                t.HasCheckConstraint("ck_player_account_balances_non_negative", "amount >= 0");
                t.HasCheckConstraint("ck_player_account_balances_instrument", $"instrument IN {Instruments}");
                t.HasCheckConstraint("ck_player_account_balances_currency", $"currency IN {Currencies}");
            });
            e.HasKey(b => new { b.TenantId, b.PlayerId, b.Instrument, b.Currency });
            e.Property(b => b.Instrument).HasMaxLength(10);
            e.Property(b => b.Currency).HasColumnType("character(3)");
            e.Property(b => b.Amount).HasPrecision(18, 2);
            e.Property(b => b.Version).IsRowVersion();
        });

        modelBuilder.Entity<PlayerAccountTransactionRow>(e =>
        {
            e.ToTable("player_account_transactions", t =>
            {
                t.HasCheckConstraint("ck_player_account_transactions_kind", "kind IN ('BuyIn','PlaqueExchange','HandResult','CashOut','Discount','MarkerIssue','MarkerRepayment','CryptoPurchase','ChipAdjustment')");
                t.HasCheckConstraint("ck_player_account_transactions_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_player_account_transactions_instrument", $"instrument IN {Instruments}");
                t.HasCheckConstraint("ck_player_account_transactions_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_player_account_transactions_amount", "amount <> 0 AND (kind IN ('HandResult','ChipAdjustment') OR amount > 0)");
                t.HasCheckConstraint("ck_player_account_transactions_shift", "(kind IN ('BuyIn','CashOut','MarkerIssue','MarkerRepayment','CryptoPurchase')) = (shift_id IS NOT NULL)");
                t.HasCheckConstraint("ck_player_account_transactions_table", "(kind IN ('PlaqueExchange','HandResult')) = (table_code IS NOT NULL)");
                t.HasCheckConstraint("ck_player_account_transactions_discount", "(kind = 'Discount') = (discount_percent IS NOT NULL AND loss_base IS NOT NULL AND second_approval_required)");
                t.HasCheckConstraint("ck_player_account_transactions_percent", "discount_percent IS NULL OR (discount_percent >= 0 AND discount_percent <= 100)");
                t.HasCheckConstraint("ck_player_account_transactions_pending", "(status = 'Pending') = (decided_by IS NULL)");
                t.HasCheckConstraint("ck_player_account_transactions_four_eyes", "NOT second_approval_required OR decided_by IS NULL OR decided_by <> requested_by");
            });
            e.HasKey(o => new { o.TenantId, o.Id });
            e.Property(o => o.Id).ValueGeneratedNever();
            e.Property(o => o.Kind).HasMaxLength(20);
            e.Property(o => o.Instrument).HasMaxLength(10);
            e.Property(o => o.Currency).HasColumnType("character(3)");
            e.Property(o => o.Amount).HasPrecision(18, 2);
            e.Property(o => o.TableCode).HasMaxLength(20);
            e.Property(o => o.Note).HasMaxLength(1000);
            e.Property(o => o.Status).HasMaxLength(10);
            e.Property(o => o.Terminal).HasMaxLength(100);
            e.Property(o => o.ReasonCode).HasMaxLength(50);
            e.Property(o => o.DecisionTerminal).HasMaxLength(100);
            e.Property(o => o.DecisionReasonCode).HasMaxLength(50);
            e.Property(o => o.DiscountPercent).HasPrecision(5, 2);
            e.Property(o => o.LossBase).HasPrecision(18, 2);
            e.Property(o => o.Version).IsRowVersion();
            e.HasIndex(o => new { o.TenantId, o.PlayerId, o.RequestedAt, o.Id });
            e.HasIndex(o => new { o.TenantId, o.PlayerId, o.Currency, o.RequestedAt });
            e.HasIndex(o => new { o.TenantId, o.ShiftId }).HasFilter("shift_id IS NOT NULL");
            e.HasIndex(o => new { o.TenantId, o.RequestedBy, o.RequestedAt }).HasFilter("kind = 'HandResult'");
            e.HasIndex(o => new { o.TenantId, o.DecidedAt }).HasFilter("kind <> 'HandResult' AND status = 'Approved'"); // günlük kasa özeti, onay zamanıyla (Spec 019)
            e.HasMany(o => o.Entries).WithOne().HasForeignKey(l => new { l.TenantId, l.TransactionId });
        });

        modelBuilder.Entity<PlayerLedgerEntryRow>(e =>
        {
            e.ToTable("player_ledger_entries", t =>
            {
                t.HasCheckConstraint("ck_player_ledger_entries_holder", "holder IN ('Player','Drawer','Table','Outside','House')");
                t.HasCheckConstraint("ck_player_ledger_entries_amount", "amount <> 0");
                t.HasCheckConstraint("ck_player_ledger_entries_instrument", $"instrument IN {Instruments}");
                t.HasCheckConstraint("ck_player_ledger_entries_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_player_ledger_entries_shift", "(holder = 'Drawer') = (shift_id IS NOT NULL)");
                t.HasCheckConstraint("ck_player_ledger_entries_table", "(holder = 'Table') = (table_code IS NOT NULL)");
            });
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedNever();
            e.Property(l => l.Holder).HasMaxLength(10);
            e.Property(l => l.TableCode).HasMaxLength(20);
            e.Property(l => l.Instrument).HasMaxLength(10);
            e.Property(l => l.Currency).HasColumnType("character(3)");
            e.Property(l => l.Amount).HasPrecision(18, 2);
            e.HasIndex(l => new { l.TenantId, l.ShiftId }).HasFilter("shift_id IS NOT NULL");
            e.HasIndex(l => new { l.TenantId, l.OccurredAt });
            e.HasIndex(l => new { l.TenantId, l.TransactionId });
            e.HasIndex(l => new { l.TenantId, l.TableCode, l.Currency }).HasFilter("holder = 'Table'");
        });
    }
}

internal sealed class PlayerAccountBalanceRow
{
    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public uint Version { get; set; }
}

internal sealed class PlayerAccountTransactionRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid PlayerId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    /// <summary>El sonucunda işaretli; diğer türlerde pozitif.</summary>
    public decimal Amount { get; set; }

    public Guid? ShiftId { get; set; }

    public string? TableCode { get; set; }

    /// <summary>Serbest metin (discount gerekçesi): kişisel veya sağlık verisi yazılmaz.</summary>
    public string? Note { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid RequestedBy { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public bool SecondApprovalRequired { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public decimal? DiscountPercent { get; set; }

    public decimal? LossBase { get; set; }

    public uint Version { get; set; }

    public List<PlayerLedgerEntryRow> Entries { get; set; } = [];
}

internal sealed class PlayerLedgerEntryRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid TransactionId { get; set; }

    public string Holder { get; set; } = string.Empty;

    public Guid? ShiftId { get; set; }

    public string? TableCode { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    /// <summary>Satırın yazıldığı an (karar anı); mutabakat aralığı bununla süzülür.</summary>
    public DateTimeOffset OccurredAt { get; set; }
}
