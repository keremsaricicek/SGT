using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Accounting.Infrastructure.Persistence;

/// <summary>
/// Muhasebe şeması. Yevmiye, satırlar, dönem kilitleri append-only; başlık/karar tabloları yalnız kontrollü karar geçişine açıktır (Spec 034-036).
/// Açıklama alanlarına kişisel/sağlık verisi yazılmaz.
/// </summary>
public sealed class AccountingDbContext(DbContextOptions<AccountingDbContext> options) : DbContext(options)
{
    public const string Schema = "accounting";

    internal DbSet<AccountRow> Accounts => Set<AccountRow>();

    internal DbSet<JournalRow> Journals => Set<JournalRow>();

    internal DbSet<JournalLineRow> JournalLines => Set<JournalLineRow>();

    internal DbSet<ReversalRow> Reversals => Set<ReversalRow>();

    internal DbSet<MappingProposalRow> MappingProposals => Set<MappingProposalRow>();

    internal DbSet<SuspenseRow> Suspense => Set<SuspenseRow>();

    internal DbSet<PeriodLockRow> PeriodLocks => Set<PeriodLockRow>();

    internal DbSet<PeriodReopeningRow> PeriodReopenings => Set<PeriodReopeningRow>();

    internal DbSet<PeriodReclosureRow> PeriodReclosures => Set<PeriodReclosureRow>();

    internal DbSet<PeriodBalanceRow> PeriodBalances => Set<PeriodBalanceRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<AccountRow>(e =>
        {
            e.ToTable("accounts");
            e.HasKey(a => new { a.TenantId, a.Code });
            e.Property(a => a.Code).HasMaxLength(20);
            e.Property(a => a.Name).HasMaxLength(150);
            e.Property(a => a.Kind).HasMaxLength(12);
            e.Property(a => a.Terminal).HasMaxLength(100);
            e.Property(a => a.ReasonCode).HasMaxLength(50);
            e.Property(a => a.Version).IsRowVersion();
        });

        modelBuilder.Entity<JournalRow>(e =>
        {
            e.ToTable("journals");
            e.HasKey(j => new { j.TenantId, j.Id });
            e.HasIndex(j => new { j.TenantId, j.Number }).IsUnique();
            e.HasIndex(j => new { j.TenantId, j.EntryDate });
            e.HasIndex(j => new { j.TenantId, j.SourceEventId, j.SourceSeq }).IsUnique().HasFilter("source_event_id IS NOT NULL").HasDatabaseName("ux_journals_source_once");
            e.HasIndex(j => new { j.TenantId, j.ReversesJournalId }).IsUnique().HasFilter("reverses_journal_id IS NOT NULL").HasDatabaseName("ux_journals_one_reversal");
            e.Property(j => j.Description).HasMaxLength(500);
            e.Property(j => j.Source).HasMaxLength(10);
            e.Property(j => j.SourceKey).HasMaxLength(60);
            e.Property(j => j.Terminal).HasMaxLength(100);
            e.Property(j => j.ReasonCode).HasMaxLength(50);
            e.HasMany(j => j.Lines).WithOne().HasForeignKey(l => new { l.TenantId, l.JournalId }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<JournalLineRow>(e =>
        {
            e.ToTable("journal_lines");
            e.HasKey(l => new { l.TenantId, l.JournalId, l.LineNo });
            // Kapsayıcı indeks: hesap bazlı toplamlar (amount, try_amount) tabloya inmeden indeksten okunur.
            e.HasIndex(l => new { l.TenantId, l.AccountCode, l.Currency }).IncludeProperties(l => new { l.Amount, l.TryAmount });
            e.HasOne<AccountRow>().WithMany().HasForeignKey(l => new { l.TenantId, l.AccountCode }).OnDelete(DeleteBehavior.Restrict);
            e.Property(l => l.AccountCode).HasMaxLength(20);
            e.Property(l => l.Currency).HasColumnType("char(3)");
            e.Property(l => l.Amount).HasPrecision(18, 2);
            e.Property(l => l.RateTry).HasPrecision(18, 6);
            e.Property(l => l.TryAmount).HasPrecision(18, 2);
            e.Property(l => l.Memo).HasMaxLength(200);
        });

        modelBuilder.Entity<ReversalRow>(e =>
        {
            e.ToTable("reversal_requests");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.JournalId }).IsUnique().HasFilter("status IN ('Pending','Approved')").HasDatabaseName("ux_reversal_requests_one_active");
            e.HasOne<JournalRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.JournalId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<JournalRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReversalJournalId }).OnDelete(DeleteBehavior.Restrict);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<MappingProposalRow>(e =>
        {
            e.ToTable("mapping_proposals");
            e.HasKey(m => new { m.TenantId, m.Id });
            e.HasIndex(m => new { m.TenantId, m.RequestedAt, m.Id });
            e.HasIndex(m => new { m.TenantId, m.SourceKey, m.DecidedAt });
            e.HasIndex(m => new { m.TenantId, m.SourceKey }).IsUnique().HasFilter("status = 'Pending'").HasDatabaseName("ux_mapping_proposals_one_pending");
            e.Property(m => m.SourceKey).HasMaxLength(60);
            e.Property(m => m.DebitAccount).HasMaxLength(20);
            e.Property(m => m.CreditAccount).HasMaxLength(20);
            e.Property(m => m.TaxAccount).HasMaxLength(20);
            e.Property(m => m.TaxRatePercent).HasPrecision(5, 2);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<SuspenseRow>(e =>
        {
            e.ToTable("suspense_items");
            e.HasKey(s => new { s.TenantId, s.Id });
            e.HasIndex(s => new { s.TenantId, s.SourceEventId, s.Seq }).IsUnique().HasDatabaseName("ux_suspense_items_source_once");
            e.HasIndex(s => new { s.TenantId, s.Status, s.RecordedAt, s.Id });
            e.HasOne<JournalRow>().WithMany().HasForeignKey(s => new { s.TenantId, s.JournalId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(s => s.SourceKey).HasMaxLength(60);
            e.Property(s => s.Currency).HasColumnType("char(3)");
            e.Property(s => s.Amount).HasPrecision(18, 2);
            e.Property(s => s.Description).HasMaxLength(500);
            e.Property(s => s.Reason).HasMaxLength(20);
            e.Property(s => s.Status).HasMaxLength(10);
            e.Property(s => s.Terminal).HasMaxLength(100);
            e.Property(s => s.ReasonCode).HasMaxLength(50);
            e.Property(s => s.ResolveTerminal).HasMaxLength(100);
            e.Property(s => s.ResolveReasonCode).HasMaxLength(50);
            e.Property(s => s.Version).IsRowVersion();
        });

        modelBuilder.Entity<PeriodLockRow>(e =>
        {
            e.ToTable("period_locks");
            e.HasKey(p => new { p.TenantId, p.Id });
            e.HasIndex(p => new { p.TenantId, p.Year, p.Month }).IsUnique();
            e.Property(p => p.Terminal).HasMaxLength(100);
            e.Property(p => p.ReasonCode).HasMaxLength(50);
        });

        // Yeniden açma talebi (dört göz). Kilit silinmez; onaylı talep dönemi etkin açık yapar. Aynı döneme tek bekleyen talep, tek onaylı açma.
        modelBuilder.Entity<PeriodReopeningRow>(e =>
        {
            e.ToTable("period_reopenings");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Year, r.Month }).IsUnique().HasFilter("status = 'Pending'").HasDatabaseName("ux_period_reopenings_one_active");
            e.Property(r => r.Year).HasColumnName("year");
            ConfigureDecision(e);
        });

        // Yeniden kapatma (Spec 052 KK6): her onaylı açma en çok bir kez kapatılır; nesil dönem başına artar. created_tx/tetikleyiciler migration'da.
        modelBuilder.Entity<PeriodReclosureRow>(e =>
        {
            e.ToTable("period_reclosures");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.ReopeningId }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.Year, r.Month, r.Generation }).IsUnique();
            e.HasOne<PeriodReopeningRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReopeningId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        // Dönem kapanışında üretilen, hesap + para birimi bazında ayın NET hareketi (append-only; tetikleyici/FK migration'da). Raporların açılış bakiyesi buradan okunur.
        modelBuilder.Entity<PeriodBalanceRow>(e =>
        {
            e.ToTable("period_balances");
            e.HasKey(b => new { b.TenantId, b.Year, b.Month, b.Generation, b.AccountCode, b.Currency });
            e.Property(b => b.AccountCode).HasMaxLength(20);
            e.Property(b => b.Currency).HasColumnType("char(3)");
            e.Property(b => b.Amount).HasPrecision(18, 2);
            e.Property(b => b.TryAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<JournalCounterRow>(e =>
        {
            e.ToTable("journal_counters");
            e.HasKey(c => c.TenantId);
        });
    }

    private static void ConfigureDecision<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> e)
        where T : DecisionRow
    {
        e.Property(r => r.Status).HasMaxLength(10);
        e.Property(r => r.Terminal).HasMaxLength(100);
        e.Property(r => r.ReasonCode).HasMaxLength(50);
        e.Property(r => r.DecisionTerminal).HasMaxLength(100);
        e.Property(r => r.DecisionReasonCode).HasMaxLength(50);
        e.Property(r => r.Version).IsRowVersion();
    }
}

internal abstract class AuditedRow
{
    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

/// <summary>İsteyen denetim alanları (AuditedRow) + dört göz karar alanları.</summary>
internal abstract class DecisionRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class AccountRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class JournalRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public long Number { get; set; }

    public DateOnly EntryDate { get; set; }

    public string Description { get; set; } = string.Empty;

    public string Source { get; set; } = string.Empty;

    public string? SourceKey { get; set; }

    public Guid? SourceEventId { get; set; }

    public int SourceSeq { get; set; }

    public Guid? ReversesJournalId { get; set; }

    public DateTimeOffset PostedAt { get; set; }

    public List<JournalLineRow> Lines { get; set; } = [];
}

internal sealed class JournalLineRow
{
    public Guid TenantId { get; set; }

    public Guid JournalId { get; set; }

    public int LineNo { get; set; }

    public string AccountCode { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public decimal RateTry { get; set; }

    public decimal TryAmount { get; set; }

    public string? Memo { get; set; }
}

internal sealed class ReversalRow : DecisionRow
{
    public Guid JournalId { get; set; }

    public DateOnly EntryDate { get; set; }

    public Guid? ReversalJournalId { get; set; }
}

internal sealed class PeriodReopeningRow : DecisionRow
{
    public int Year { get; set; }

    public int Month { get; set; }
}

internal sealed class MappingProposalRow : DecisionRow
{
    public string SourceKey { get; set; } = string.Empty;

    public string DebitAccount { get; set; } = string.Empty;

    public string CreditAccount { get; set; } = string.Empty;

    public decimal? TaxRatePercent { get; set; }

    public string? TaxAccount { get; set; }
}

internal sealed class SuspenseRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid SourceEventId { get; set; }

    public int Seq { get; set; }

    public string SourceKey { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string Description { get; set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; set; }

    public string Reason { get; set; } = string.Empty;

    public DateTimeOffset RecordedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? JournalId { get; set; }

    public Guid? ResolvedBy { get; set; }

    public string? ResolveTerminal { get; set; }

    public string? ResolveReasonCode { get; set; }

    public Guid? ResolveCorrelationId { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class PeriodLockRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public DateTimeOffset LockedAt { get; set; }
}

internal sealed class PeriodReclosureRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public Guid ReopeningId { get; set; }

    public int Generation { get; set; }

    public DateTimeOffset ClosedAt { get; set; }
}

internal sealed class PeriodBalanceRow
{
    public int Generation { get; set; }

    public Guid TenantId { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public string AccountCode { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public decimal TryAmount { get; set; }
}

internal sealed class JournalCounterRow
{
    public Guid TenantId { get; set; }

    public long LastNumber { get; set; }
}
