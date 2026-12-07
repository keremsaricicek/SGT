using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Slot.Infrastructure.Persistence;

/// <summary>Progressive jackpot tabloları (Spec 075). Hareketler append-only; tetikleyiciler migration'dadır.</summary>
public sealed partial class SlotDbContext
{
    internal DbSet<ProgressiveRow> Progressives => Set<ProgressiveRow>();

    internal DbSet<ProgressiveMovementRow> ProgressiveMovements => Set<ProgressiveMovementRow>();

    internal DbSet<ProgressiveHitRow> ProgressiveHits => Set<ProgressiveHitRow>();

    private static void ConfigureProgressive(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProgressiveRow>(e =>
        {
            e.ToTable("progressives", t =>
            {
                t.HasCheckConstraint("ck_progressives_level", "level IN ('Mini','Minor','Major','Grand')");
                t.HasCheckConstraint("ck_progressives_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_progressives_code", "code ~ '^[A-Z0-9-]{2,30}$'");
                t.HasCheckConstraint("ck_progressives_amounts", "seed >= 0 AND contribution_percent BETWEEN 0 AND 100 AND balance >= seed AND (ceiling IS NULL OR (ceiling > seed AND balance <= ceiling))");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Code }).IsUnique();
            e.Property(r => r.Code).HasMaxLength(30);
            e.Property(r => r.Name).HasMaxLength(100);
            e.Property(r => r.Level).HasMaxLength(10);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.Seed).HasPrecision(18, 2);
            e.Property(r => r.ContributionPercent).HasPrecision(7, 4);
            e.Property(r => r.Ceiling).HasPrecision(18, 2);
            e.Property(r => r.Balance).HasPrecision(18, 2);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<ProgressiveMovementRow>(e =>
        {
            e.ToTable("progressive_movements", t =>
            {
                t.HasCheckConstraint("ck_progressive_movements_kind", "kind IN ('Contribution','Hit')");
                t.HasCheckConstraint("ck_progressive_movements_sign", "(kind = 'Contribution' AND delta >= 0 AND base_amount > 0) OR (kind = 'Hit' AND delta < 0 AND base_amount IS NULL)");
            });
            e.HasKey(r => new { r.TenantId, r.Kind, r.RequestId });
            e.HasIndex(r => new { r.TenantId, r.JackpotId, r.At });
            e.Property(r => r.Kind).HasMaxLength(12);
            e.Property(r => r.Delta).HasPrecision(18, 2);
            e.Property(r => r.BalanceAfter).HasPrecision(18, 2);
            e.Property(r => r.BaseAmount).HasPrecision(18, 2);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<ProgressiveHitRow>(e =>
        {
            e.ToTable("progressive_hits", t =>
            {
                t.HasCheckConstraint("ck_progressive_hits_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_progressive_hits_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                t.HasCheckConstraint("ck_progressive_hits_decision", "(status = 'Pending') = (decided_by IS NULL AND decided_at IS NULL) AND (status = 'Approved') = (awarded_amount IS NOT NULL) AND expected_award > 0 AND (awarded_amount IS NULL OR awarded_amount = expected_award)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.JackpotId }).IsUnique().HasFilter("status = 'Pending'");
            e.Property(r => r.AssetNumber).HasMaxLength(30);
            e.Property(r => r.Note).HasMaxLength(500);
            e.Property(r => r.Status).HasMaxLength(10);
            e.Property(r => r.AwardedAmount).HasPrecision(18, 2);
            e.Property(r => r.ExpectedAward).HasPrecision(18, 2);
            e.Property(r => r.RequestedTerminal).HasMaxLength(100);
            e.Property(r => r.RequestedReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });
    }
}

internal sealed class ProgressiveRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Level { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Seed { get; set; }

    public decimal ContributionPercent { get; set; }

    public decimal? Ceiling { get; set; }

    public decimal Balance { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class ProgressiveMovementRow
{
    public Guid TenantId { get; set; }

    public Guid RequestId { get; set; }

    public Guid JackpotId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public decimal Delta { get; set; }

    public decimal BalanceAfter { get; set; }

    public decimal? BaseAmount { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class ProgressiveHitRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid JackpotId { get; set; }

    public string AssetNumber { get; set; } = string.Empty;

    public string Note { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public decimal? AwardedAmount { get; set; }

    public decimal ExpectedAward { get; set; }

    public Guid RequestedBy { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public string RequestedTerminal { get; set; } = string.Empty;

    public string RequestedReasonCode { get; set; } = string.Empty;

    public Guid RequestedCorrelationId { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public uint Version { get; set; }
}
