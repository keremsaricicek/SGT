using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

/// <summary>
/// Finance modülünün şeması. İşlem, defter, açılış ve sayım satırları append-only'dir; defter satırları
/// işlem ve para birimi bazında dengeli olmak zorundadır (veritabanı tetikleyicileri, Spec 006 KK7).
/// </summary>
public sealed partial class FinanceDbContext(DbContextOptions<FinanceDbContext> options) : DbContext(options)
{
    public const string Schema = "finance";

    internal DbSet<ShiftRow> Shifts => Set<ShiftRow>();

    internal DbSet<CageTransactionRow> Transactions => Set<CageTransactionRow>();

    internal DbSet<AdjustmentRequestRow> AdjustmentRequests => Set<AdjustmentRequestRow>();

    internal DbSet<VaultBalanceRow> VaultBalances => Set<VaultBalanceRow>();

    internal DbSet<VaultOperationRow> VaultOperations => Set<VaultOperationRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<ShiftRow>(e =>
        {
            e.ToTable("cashier_shifts");
            e.HasKey(s => s.Id);
            e.Property(s => s.Terminal).HasMaxLength(100);
            e.Property(s => s.ClosingNote).HasMaxLength(1000);
            e.Property(s => s.Version).IsRowVersion();
            e.HasIndex(s => new { s.TenantId, s.CashierId }).IsUnique().HasFilter("closed_at IS NULL");
            e.HasIndex(s => new { s.TenantId, s.Terminal }).IsUnique().HasFilter("closed_at IS NULL");
            e.HasMany(s => s.Opening).WithOne().HasForeignKey(o => o.ShiftId);
            e.HasMany(s => s.Transactions).WithOne().HasForeignKey(t => t.ShiftId);
            e.HasMany(s => s.ClosingCounts).WithOne().HasForeignKey(c => c.ShiftId);
        });

        modelBuilder.Entity<OpeningAmountRow>(e =>
        {
            e.ToTable("shift_opening_amounts");
            e.HasKey(o => new { o.ShiftId, o.Instrument, o.Currency });
            e.Property(o => o.Instrument).HasMaxLength(10);
            e.Property(o => o.Currency).HasMaxLength(3);
            e.Property(o => o.Amount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<CageTransactionRow>(e =>
        {
            e.ToTable("cage_transactions");
            e.HasKey(t => t.Id);
            e.Property(t => t.Id).ValueGeneratedNever();
            e.HasIndex(t => new { t.TenantId, t.OccurredAt });
            e.HasIndex(t => new { t.TenantId, t.PlayerId });
            e.Property(t => t.Type).HasMaxLength(30);
            e.Property(t => t.Currency).HasMaxLength(3);
            e.Property(t => t.Amount).HasPrecision(18, 2);
            e.Property(t => t.Rate).HasPrecision(18, 6);
            e.Property(t => t.Terminal).HasMaxLength(100);
            e.Property(t => t.ReasonCode).HasMaxLength(50);
            e.HasIndex(t => t.ReversesId).IsUnique().HasFilter("reverses_id IS NOT NULL"); // bir işlem bir kez ters çevrilir
            e.HasMany(t => t.Entries).WithOne().HasForeignKey(l => l.TransactionId);
        });

        modelBuilder.Entity<LedgerEntryRow>(e =>
        {
            e.ToTable("ledger_entries");
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedNever();
            e.Property(l => l.Account).HasMaxLength(20);
            e.Property(l => l.Instrument).HasMaxLength(10);
            e.Property(l => l.Currency).HasMaxLength(3);
            e.Property(l => l.Amount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<AdjustmentRequestRow>(e =>
        {
            e.ToTable("cage_adjustment_requests");
            e.HasKey(r => r.Id);
            e.HasIndex(r => new { r.TenantId, r.ShiftId });
            e.Property(r => r.Note).HasMaxLength(1000);
            e.Property(r => r.Status).HasMaxLength(20);
            e.Property(r => r.Version).IsRowVersion();
        });

        ConfigureVault(modelBuilder);
        ConfigurePlayerAccounts(modelBuilder);
        ConfigureMarkersCrypto(modelBuilder);
        ConfigureCashComps(modelBuilder);
        ConfigureSettings(modelBuilder);
        ConfigureHandIntake(modelBuilder);
        ConfigureFbCash(modelBuilder);
        ConfigureStaffPayouts(modelBuilder);
        ConfigureHotelCash(modelBuilder);
        ConfigurePromoCash(modelBuilder);

        modelBuilder.Entity<ClosingCountRow>(e =>
        {
            e.ToTable("shift_closing_counts");
            e.HasKey(c => new { c.ShiftId, c.Instrument, c.Currency });
            e.Property(c => c.Instrument).HasMaxLength(10);
            e.Property(c => c.Currency).HasMaxLength(3);
            e.Property(c => c.Expected).HasPrecision(18, 2);
            e.Property(c => c.Counted).HasPrecision(18, 2);
        });
    }

    private const string Instruments = "('Cash','Chips','Plaque')";
    private const string Currencies = "('TRY','EUR','GBP','USD')";

    // Ana kasa (Spec 015/016). Satırlar append-only, başlıkta onaydan sonra alan değişmez; kurallar migration'daki tetikleyicilerde.
    private static void ConfigureVault(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<VaultBalanceRow>(e =>
        {
            e.ToTable("vault_balances", t =>
            {
                t.HasCheckConstraint("ck_vault_balances_non_negative", "amount >= 0");
                t.HasCheckConstraint("ck_vault_balances_instrument", $"instrument IN {Instruments}");
                t.HasCheckConstraint("ck_vault_balances_currency", $"currency IN {Currencies}");
            });
            e.HasKey(b => new { b.TenantId, b.Instrument, b.Currency });
            e.Property(b => b.Instrument).HasMaxLength(10);
            e.Property(b => b.Currency).HasColumnType("character(3)");
            e.Property(b => b.Amount).HasPrecision(18, 2);
            e.Property(b => b.Version).IsRowVersion();
        });

        modelBuilder.Entity<VaultOperationRow>(e =>
        {
            e.ToTable("vault_operations", t =>
            {
                t.HasCheckConstraint("ck_vault_operations_kind", "kind IN ('ExternalIn','ExternalOut','DrawerIssue','DrawerReturn','Count','TableFill','TableCredit','TableDrop','TableDropCorrection')");
                t.HasCheckConstraint("ck_vault_operations_table", "(kind IN ('TableFill','TableCredit','TableDrop','TableDropCorrection')) = (table_code IS NOT NULL) AND (kind IN ('TableDrop','TableDropCorrection')) = (drop_session_id IS NOT NULL) AND (kind = 'TableDropCorrection') = (reverses_id IS NOT NULL) AND (variance_flagged = false OR kind = 'TableDrop')");
                t.HasCheckConstraint("ck_vault_operations_table_four_eyes", "kind NOT IN ('TableFill','TableCredit','TableDrop','TableDropCorrection') OR second_approval_required");
                t.HasCheckConstraint("ck_vault_operations_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_vault_operations_shift", "(kind IN ('DrawerIssue','DrawerReturn')) = (shift_id IS NOT NULL)");
                t.HasCheckConstraint("ck_vault_operations_pending", "(status = 'Pending') = (decided_by IS NULL)");
                t.HasCheckConstraint("ck_vault_operations_four_eyes", "NOT second_approval_required OR decided_by IS NULL OR decided_by <> requested_by");
            });
            e.HasKey(o => new { o.TenantId, o.Id });
            e.Property(o => o.Id).ValueGeneratedNever();
            e.Property(o => o.Kind).HasMaxLength(20);
            e.Property(o => o.Status).HasMaxLength(10);
            e.Property(o => o.Note).HasMaxLength(1000);
            e.Property(o => o.Terminal).HasMaxLength(100);
            e.Property(o => o.ReasonCode).HasMaxLength(50);
            e.Property(o => o.DecisionTerminal).HasMaxLength(100);
            e.Property(o => o.DecisionReasonCode).HasMaxLength(50);
            e.Property(o => o.Version).IsRowVersion();
            e.HasIndex(o => new { o.TenantId, o.RequestedAt, o.Id });
            e.HasIndex(o => new { o.TenantId, o.Status, o.RequestedAt });
            e.HasIndex(o => new { o.TenantId, o.ShiftId }).HasFilter("shift_id IS NOT NULL");
            e.Property(o => o.TableCode).HasMaxLength(20);
            e.HasIndex(o => new { o.TenantId, o.ReversesId }).IsUnique().HasFilter("reverses_id IS NOT NULL AND status <> 'Rejected'"); // bir sayım tek seferlik düzeltilir
            e.HasIndex(o => new { o.TenantId, o.DropSessionId, o.RequestedAt }).HasFilter("drop_session_id IS NOT NULL"); // oturum girişleri
            e.HasIndex(o => new { o.TenantId, o.Kind, o.RequestedAt }).HasFilter("table_code IS NOT NULL"); // masa işlemi listeleri
            e.HasMany(o => o.Lines).WithOne().HasForeignKey(l => new { l.TenantId, l.OperationId });
            e.HasMany(o => o.Entries).WithOne().HasForeignKey(l => new { l.TenantId, l.OperationId });
            e.HasMany(o => o.CountResults).WithOne().HasForeignKey(l => new { l.TenantId, l.OperationId });
        });

        modelBuilder.Entity<VaultOperationLineRow>(e =>
        {
            e.ToTable("vault_operation_lines", t =>
            {
                t.HasCheckConstraint("ck_vault_operation_lines_amount", "amount > 0 AND (expected IS NULL OR expected >= 0)");
                t.HasCheckConstraint("ck_vault_operation_lines_instrument", $"instrument IN {Instruments}");
                t.HasCheckConstraint("ck_vault_operation_lines_currency", $"currency IN {Currencies}");
            });
            e.HasKey(l => new { l.TenantId, l.OperationId, l.Instrument, l.Currency });
            e.Property(l => l.Instrument).HasMaxLength(10);
            e.Property(l => l.Currency).HasColumnType("character(3)");
            e.Property(l => l.Amount).HasPrecision(18, 2);
            e.Property(l => l.Expected).HasPrecision(18, 2);
        });

        modelBuilder.Entity<VaultLedgerEntryRow>(e =>
        {
            e.ToTable("vault_ledger_entries", t =>
            {
                t.HasCheckConstraint("ck_vault_ledger_entries_account", "account IN ('Vault','Drawer','External','Table','Drop')");
                t.HasCheckConstraint("ck_vault_ledger_entries_table", "(account IN ('Table','Drop')) = (table_code IS NOT NULL)");
                t.HasCheckConstraint("ck_vault_ledger_entries_amount", "amount <> 0");
                t.HasCheckConstraint("ck_vault_ledger_entries_instrument", $"instrument IN {Instruments}");
                t.HasCheckConstraint("ck_vault_ledger_entries_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_vault_ledger_entries_shift", "(account = 'Drawer') = (shift_id IS NOT NULL)");
            });
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedNever();
            e.Property(l => l.Account).HasMaxLength(10);
            e.Property(l => l.Instrument).HasMaxLength(10);
            e.Property(l => l.Currency).HasColumnType("character(3)");
            e.Property(l => l.Amount).HasPrecision(18, 2);
            e.Property(l => l.TableCode).HasMaxLength(20);
            e.HasIndex(l => new { l.TenantId, l.ShiftId }).HasFilter("shift_id IS NOT NULL");
            e.HasIndex(l => new { l.TenantId, l.TableCode, l.Instrument, l.Currency }).HasFilter("account = 'Table'").IncludeProperties(l => l.Amount); // masa defter stoğu
            e.HasIndex(l => new { l.TenantId, l.OperationId });
            e.HasIndex(l => new { l.TenantId, l.Instrument, l.Currency }).HasFilter("account = 'Vault'").IncludeProperties(l => l.Amount); // bakiye = defter tutarlılık kontrolü (Spec 019)
        });

        modelBuilder.Entity<DropSessionRow>(e =>
        {
            e.ToTable("drop_count_sessions", t =>
            {
                t.HasCheckConstraint("ck_drop_count_sessions_status", "status IN ('Open','Closed')");
                t.HasCheckConstraint("ck_drop_count_sessions_closed", "(status = 'Closed') = (closed_at IS NOT NULL AND closed_by IS NOT NULL)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Status).HasMaxLength(10);
            e.Property(r => r.OpenedTerminal).HasMaxLength(100);
            e.Property(r => r.OpenedReasonCode).HasMaxLength(50);
            e.Property(r => r.ClosedTerminal).HasMaxLength(100);
            e.Property(r => r.ClosedReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
            e.HasIndex(r => new { r.TenantId, r.OpenedAt, r.Id });
            e.HasIndex(r => r.TenantId).IsUnique().HasFilter("status = 'Open'"); // aynı anda tek açık oturum
        });

        modelBuilder.Entity<VaultCountResultRow>(e =>
        {
            e.ToTable("vault_count_results", t =>
            {
                t.HasCheckConstraint("ck_vault_count_results_amounts", "expected >= 0 AND counted >= 0");
                t.HasCheckConstraint("ck_vault_count_results_instrument", $"instrument IN {Instruments}");
                t.HasCheckConstraint("ck_vault_count_results_currency", $"currency IN {Currencies}");
            });
            e.HasKey(r => new { r.TenantId, r.OperationId, r.Instrument, r.Currency });
            e.Property(r => r.Instrument).HasMaxLength(10);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.Expected).HasPrecision(18, 2);
            e.Property(r => r.Counted).HasPrecision(18, 2);
        });
    }
}

internal sealed class ShiftRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid CashierId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public DateTimeOffset OpenedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public string? ClosingNote { get; set; }

    /// <summary>Her işlemde değişir; eşzamanlı işlemler xmin ile çakışır (aynı çekmecenin iki kez harcanmasını önler).</summary>
    public int TransactionCount { get; set; }

    public uint Version { get; set; }

    public List<OpeningAmountRow> Opening { get; set; } = [];

    public List<CageTransactionRow> Transactions { get; set; } = [];

    public List<ClosingCountRow> ClosingCounts { get; set; } = [];
}

internal sealed class OpeningAmountRow
{
    public Guid ShiftId { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }
}

internal sealed class CageTransactionRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ShiftId { get; set; }

    public string Type { get; set; } = string.Empty;

    public Guid PlayerId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal? Rate { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public Guid? ReversesId { get; set; }

    public List<LedgerEntryRow> Entries { get; set; } = [];
}

internal sealed class LedgerEntryRow
{
    public Guid Id { get; set; }

    public Guid TransactionId { get; set; }

    public string Account { get; set; } = string.Empty;

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }
}

internal sealed class ClosingCountRow
{
    public Guid ShiftId { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Expected { get; set; }

    public decimal Counted { get; set; }
}

internal sealed class AdjustmentRequestRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ShiftId { get; set; }

    public Guid TransactionId { get; set; }

    public string Note { get; set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; set; }

    public Guid RequestedBy { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public Guid? ReversalId { get; set; }

    public uint Version { get; set; }
}

internal sealed class VaultBalanceRow
{
    public Guid TenantId { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public uint Version { get; set; }
}

internal sealed class VaultOperationRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Kind { get; set; } = string.Empty;

    public Guid? ShiftId { get; set; }

    /// <summary>Serbest metin: kişisel veya sağlık verisi yazılmaz.</summary>
    public string Note { get; set; } = string.Empty;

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

    public uint Version { get; set; }

    /// <summary>Masa işlemlerinde (fill, credit, drop, düzeltme) masa kodu; diğerlerinde null.</summary>
    public string? TableCode { get; set; }

    public Guid? DropSessionId { get; set; }

    public Guid? ReversesId { get; set; }

    public bool VarianceFlagged { get; set; }

    public List<VaultOperationLineRow> Lines { get; set; } = [];

    public List<VaultLedgerEntryRow> Entries { get; set; } = [];

    public List<VaultCountResultRow> CountResults { get; set; } = [];
}

internal sealed class VaultOperationLineRow
{
    public Guid TenantId { get; set; }

    public Guid OperationId { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    /// <summary>Yalnız drop sayımında: pit'in bildirdiği beklenen nakit.</summary>
    public decimal? Expected { get; set; }
}

internal sealed class VaultLedgerEntryRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid OperationId { get; set; }

    public string Account { get; set; } = string.Empty;

    public Guid? ShiftId { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string? TableCode { get; set; }
}

internal sealed class DropSessionRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public DateOnly BusinessDate { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset OpenedAt { get; set; }

    public Guid OpenedBy { get; set; }

    public string OpenedTerminal { get; set; } = string.Empty;

    public string OpenedReasonCode { get; set; } = string.Empty;

    public Guid OpenedCorrelationId { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public Guid? ClosedBy { get; set; }

    public string? ClosedTerminal { get; set; }

    public string? ClosedReasonCode { get; set; }

    public Guid? ClosedCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class VaultCountResultRow
{
    public Guid TenantId { get; set; }

    public Guid OperationId { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Expected { get; set; }

    public decimal Counted { get; set; }
}
