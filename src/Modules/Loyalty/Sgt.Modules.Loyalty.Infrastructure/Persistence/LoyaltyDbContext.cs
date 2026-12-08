using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence;

/// <summary>Loyalty şeması. points_entries append-only'dir (Spec 008 KK3).</summary>
public sealed partial class LoyaltyDbContext(DbContextOptions<LoyaltyDbContext> options) : DbContext(options)
{
    public const string Schema = "loyalty";

    internal DbSet<AccountRow> Accounts => Set<AccountRow>();

    internal DbSet<CompRequestRow> Comps => Set<CompRequestRow>();

    internal DbSet<AdjustmentRequestRow> Adjustments => Set<AdjustmentRequestRow>();

    internal DbSet<RuleSetRow> RuleSets => Set<RuleSetRow>();

    internal DbSet<RuleProposalRow> RuleProposals => Set<RuleProposalRow>();

    internal DbSet<DirectCompRow> DirectComps => Set<DirectCompRow>();

    internal DbSet<CompPolicyRow> CompPolicies => Set<CompPolicyRow>();

    internal DbSet<CompPolicyProposalRow> CompPolicyProposals => Set<CompPolicyProposalRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();
        ConfigurePromo(modelBuilder);

        modelBuilder.Entity<AccountRow>(e =>
        {
            e.ToTable("accounts");
            e.HasKey(a => new { a.TenantId, a.PlayerId });
            e.Property(a => a.Version).IsRowVersion();
            e.HasMany(a => a.Entries).WithOne().HasForeignKey(x => new { x.TenantId, x.PlayerId });
        });

        modelBuilder.Entity<PointsEntryRow>(e =>
        {
            e.ToTable("points_entries");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.TenantId, x.PlayerId, x.At });
            e.HasIndex(x => new { x.TenantId, x.PlayerId, x.SourceId }).IsUnique().HasFilter("kind = 'Expired'").HasDatabaseName("ux_points_entries_expiry_run");
            e.HasIndex(x => new { x.TenantId, x.Kind, x.At });
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });

        foreach (var entity in new[] { typeof(CompRequestRow), typeof(AdjustmentRequestRow) })
        {
            modelBuilder.Entity(entity, e =>
            {
                e.ToTable(entity == typeof(CompRequestRow) ? "comp_requests" : "adjustment_requests");
                e.HasKey(nameof(RequestRow.Id));
                e.HasIndex(nameof(RequestRow.TenantId), nameof(RequestRow.PlayerId));
                e.Property(nameof(RequestRow.Text)).HasMaxLength(500);
                e.Property(nameof(RequestRow.Status)).HasMaxLength(20);
                e.Property<uint>(nameof(RequestRow.Version)).IsRowVersion();
            });
        }

        modelBuilder.Entity<RuleSetRow>(e =>
        {
            e.ToTable("rule_sets");
            e.HasKey(r => new { r.TenantId, r.Version });
            e.HasIndex(r => new { r.TenantId, r.ProposalId }).IsUnique().HasFilter("proposal_id IS NOT NULL");
            e.Property(r => r.TryPerPoint).HasPrecision(18, 2);
        });

        modelBuilder.Entity<RuleProposalRow>(e =>
        {
            e.ToTable("rule_proposals");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.Property(r => r.TryPerPoint).HasPrecision(18, 2);
            e.Property(r => r.Status).HasMaxLength(20);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.DecisionTerminal).HasMaxLength(100);
            e.Property(r => r.DecisionReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<DirectCompRow>(e =>
        {
            e.ToTable("direct_comps");
            e.HasKey(c => new { c.TenantId, c.Id });
            e.HasIndex(c => new { c.TenantId, c.PlayerId, c.RequestedAt });
            e.HasIndex(c => new { c.TenantId, c.RequestedBy, c.RequestedAt });
            e.HasIndex(c => new { c.TenantId, c.Status, c.RequestedAt });
            e.Property(c => c.Kind).HasMaxLength(20);
            e.Property(c => c.Currency).HasColumnType("char(3)");
            e.Property(c => c.Amount).HasPrecision(18, 2);
            e.Property(c => c.TryRate).HasPrecision(18, 6);
            e.Property(c => c.TryAmount).HasPrecision(18, 2);
            e.Property(c => c.Description).HasMaxLength(500);
            e.Property(c => c.Status).HasMaxLength(20);
            e.Property(c => c.Terminal).HasMaxLength(100);
            e.Property(c => c.ReasonCode).HasMaxLength(50);
            e.Property(c => c.DecisionTerminal).HasMaxLength(100);
            e.Property(c => c.DecisionReasonCode).HasMaxLength(50);
            e.Property(c => c.Version).IsRowVersion();
        });

        modelBuilder.Entity<CompPolicyRow>(e =>
        {
            e.ToTable("comp_policies");
            e.HasKey(p => p.TenantId);
            e.Property(p => p.MaxPerComp).HasPrecision(18, 2);
            e.Property(p => p.ApprovalThreshold).HasPrecision(18, 2);
            e.Property(p => p.DailyUserLimit).HasPrecision(18, 2);
            e.Property(p => p.Version).IsRowVersion();
        });

        modelBuilder.Entity<CompPolicyProposalRow>(e =>
        {
            e.ToTable("comp_policy_proposals");
            e.HasKey(p => new { p.TenantId, p.Id });
            e.Property(p => p.MaxPerComp).HasPrecision(18, 2);
            e.Property(p => p.ApprovalThreshold).HasPrecision(18, 2);
            e.Property(p => p.DailyUserLimit).HasPrecision(18, 2);
            e.Property(p => p.Status).HasMaxLength(20);
            e.Property(p => p.Terminal).HasMaxLength(100);
            e.Property(p => p.ReasonCode).HasMaxLength(50);
            e.Property(p => p.DecisionTerminal).HasMaxLength(100);
            e.Property(p => p.DecisionReasonCode).HasMaxLength(50);
            e.Property(p => p.Version).IsRowVersion();
        });
    }
}

internal sealed class AccountRow
{
    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    /// <summary>Her hareket bu sayıyı değiştirir; böylece eşzamanlı harcamalar xmin ile çakışır.</summary>
    public int EntryCount { get; set; }

    public uint Version { get; set; }

    public List<PointsEntryRow> Entries { get; set; } = [];
}

internal sealed class PointsEntryRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public long Points { get; set; }

    public Guid SourceId { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>Earned kaydının kazanıldığı kural sürümü (düzeltme aynı sürümle hesaplanır).</summary>
    public int? RuleVersion { get; set; }
}

internal abstract class RequestRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    public long Points { get; set; }

    public string Text { get; set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; set; }

    public Guid RequestedBy { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class CompRequestRow : RequestRow;

internal sealed class AdjustmentRequestRow : RequestRow;

internal sealed class RuleSetRow
{
    public Guid TenantId { get; set; }

    public int Version { get; set; }

    public decimal TryPerPoint { get; set; }

    public long MinRedeemPoints { get; set; }

    public long MaxRedeemPoints { get; set; }

    public long SilverFrom { get; set; }

    public long GoldFrom { get; set; }

    public long PlatinumFrom { get; set; }

    public int ExpiryMonths { get; set; }

    public DateTimeOffset EffectiveAt { get; set; }

    /// <summary>Onaylayan öneri; eski tek-oran kaydından taşınan sürümde null.</summary>
    public Guid? ProposalId { get; set; }

    public Guid? ApprovedBy { get; set; }
}

internal sealed class RuleProposalRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public int BaseVersion { get; set; }

    public decimal TryPerPoint { get; set; }

    public long MinRedeemPoints { get; set; }

    public long MaxRedeemPoints { get; set; }

    public long SilverFrom { get; set; }

    public long GoldFrom { get; set; }

    public long PlatinumFrom { get; set; }

    public int ExpiryMonths { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid RequestedBy { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class DirectCompRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid PlayerId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public decimal TryRate { get; set; }

    public decimal TryAmount { get; set; }

    /// <summary>Serbest metin: kişisel/sağlık verisi yazılmaz.</summary>
    public string Description { get; set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; set; }

    public Guid RequestedBy { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class CompPolicyRow
{
    public Guid TenantId { get; set; }

    public decimal MaxPerComp { get; set; }

    public decimal ApprovalThreshold { get; set; }

    public decimal DailyUserLimit { get; set; }

    public uint Version { get; set; }
}

internal sealed class CompPolicyProposalRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public decimal MaxPerComp { get; set; }

    public decimal ApprovalThreshold { get; set; }

    public decimal DailyUserLimit { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid RequestedBy { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public uint Version { get; set; }
}
