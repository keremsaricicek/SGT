using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence;

/// <summary>Promosyon/kupon ve turnuva tabloları (Spec 077-078). Tetikleyiciler migration'dadır.</summary>
public sealed partial class LoyaltyDbContext
{
    private const string PromoCurrencies = "('TRY','EUR','GBP','USD')";

    internal DbSet<PromotionRow> Promotions => Set<PromotionRow>();

    internal DbSet<CouponRow> Coupons => Set<CouponRow>();

    internal DbSet<TournamentRow> Tournaments => Set<TournamentRow>();

    internal DbSet<TournamentEntryRow> TournamentEntries => Set<TournamentEntryRow>();

    internal DbSet<TournamentPrizeRow> TournamentPrizes => Set<TournamentPrizeRow>();

    private static void ConfigurePromo(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PromotionRow>(e =>
        {
            e.ToTable("promotions", t =>
            {
                t.HasCheckConstraint("ck_promotions_currency", $"currency IN {PromoCurrencies}");
                t.HasCheckConstraint("ck_promotions_code", "code ~ '^[A-Z0-9-]{2,30}$'");
                t.HasCheckConstraint("ck_promotions_values", "amount > 0 AND total_limit BETWEEN 1 AND 1000000 AND per_player_limit BETWEEN 1 AND total_limit AND issued_count BETWEEN 0 AND total_limit");
                t.HasCheckConstraint("ck_promotions_approval", "approval_status IN ('Pending','Approved','Rejected') AND (approval_decided_by IS NULL OR approval_decided_by <> defined_by)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Code }).IsUnique();
            e.Property(r => r.Code).HasMaxLength(30);
            e.Property(r => r.Name).HasMaxLength(100);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.Amount).HasPrecision(18, 2);
            e.Property(r => r.ApprovalStatus).HasMaxLength(10).HasDefaultValue("Approved");
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<CouponRow>(e =>
        {
            e.ToTable("coupons", t =>
            {
                t.HasCheckConstraint("ck_coupons_status", "status IN ('PendingApproval','Issued','Redeemed','Voided')");
                t.HasCheckConstraint("ck_coupons_currency", $"currency IN {PromoCurrencies}");
                t.HasCheckConstraint("ck_coupons_amount", "amount > 0 AND try_amount > 0 AND try_rate > 0");
                t.HasCheckConstraint("ck_coupons_code", "code ~ '^[A-Z0-9]{12}$'");
                t.HasCheckConstraint("ck_coupons_four_eyes", "approval_decided_by IS NULL OR approval_decided_by <> issued_by");
                t.HasCheckConstraint("ck_coupons_redeemed", "(status = 'Redeemed') = (redeem_request_id IS NOT NULL AND redeemed_at IS NOT NULL AND redeemed_by IS NOT NULL)");
                t.HasCheckConstraint("ck_coupons_approval", "status <> 'PendingApproval' OR (needs_approval AND approval_decided_by IS NULL)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Code }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.RedeemRequestId }).IsUnique().HasFilter("redeem_request_id IS NOT NULL");
            e.HasIndex(r => new { r.TenantId, r.PlayerId, r.IssuedAt });
            e.HasIndex(r => new { r.TenantId, r.PromotionId, r.PlayerId });
            e.HasIndex(r => new { r.TenantId, r.Status, r.IssuedAt });
            e.Property(r => r.Code).HasMaxLength(12);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.Amount).HasPrecision(18, 2);
            e.Property(r => r.TryRate).HasPrecision(18, 6);
            e.Property(r => r.TryAmount).HasPrecision(18, 2);
            e.Property(r => r.Status).HasMaxLength(16);
            e.Property(r => r.VoidReason).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<TournamentRow>(e =>
        {
            e.ToTable("tournaments", t =>
            {
                t.HasCheckConstraint("ck_tournaments_status", "status IN ('Registration','Running','FinishPending','Finished')");
                t.HasCheckConstraint("ck_tournaments_currency", $"currency IN {PromoCurrencies}");
                t.HasCheckConstraint("ck_tournaments_values", "entry_fee >= 0 AND max_players BETWEEN 2 AND 1000 AND cardinality(prize_percents) BETWEEN 1 AND 10");
                t.HasCheckConstraint("ck_tournaments_four_eyes", "finish_decided_by IS NULL OR finish_decided_by <> finish_requested_by");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Status, r.CreatedAt });
            e.Property(r => r.Name).HasMaxLength(100);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.EntryFee).HasPrecision(18, 2);
            e.Property(r => r.PrizePercents).HasColumnType("numeric(5,2)[]");
            e.Property(r => r.Status).HasMaxLength(16);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<TournamentEntryRow>(e =>
        {
            e.ToTable("tournament_entries", t => t.HasCheckConstraint("ck_tournament_entries_score", "score IS NULL OR score >= 0"));
            e.HasKey(r => new { r.TenantId, r.RegistrationId });
            e.HasIndex(r => new { r.TenantId, r.TournamentId, r.PlayerId }).IsUnique().HasFilter("withdrawn_at IS NULL");
            e.HasIndex(r => new { r.TenantId, r.TournamentId });
            e.Property(r => r.Score).HasPrecision(18, 2);
        });

        modelBuilder.Entity<TournamentPrizeRow>(e =>
        {
            e.ToTable("tournament_prizes", t => t.HasCheckConstraint("ck_tournament_prizes_amount", "amount > 0 AND place >= 1"));
            e.HasKey(r => new { r.TenantId, r.TournamentId, r.Place });
            e.Property(r => r.Amount).HasPrecision(18, 2);
        });
    }
}

internal sealed class PromotionRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public DateTimeOffset ValidUntil { get; set; }

    public int TotalLimit { get; set; }

    public int PerPlayerLimit { get; set; }

    public int IssuedCount { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid DefinedBy { get; set; }

    public Guid? ApprovalDecidedBy { get; set; }

    public DateTimeOffset? ApprovalDecidedAt { get; set; }

    /// <summary>Pending | Approved | Rejected.</summary>
    public string ApprovalStatus { get; set; } = "Pending";

    public uint Version { get; set; }
}

internal sealed class CouponRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid PromotionId { get; set; }

    public Guid PlayerId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public decimal TryRate { get; set; }

    public decimal TryAmount { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public bool NeedsApproval { get; set; }

    public Guid IssuedBy { get; set; }

    public DateTimeOffset IssuedAt { get; set; }

    public Guid? ApprovalDecidedBy { get; set; }

    public DateTimeOffset? ApprovalDecidedAt { get; set; }

    public Guid? RedeemRequestId { get; set; }

    public DateTimeOffset? RedeemedAt { get; set; }

    public Guid? RedeemedBy { get; set; }

    public string? VoidReason { get; set; }

    public uint Version { get; set; }
}

internal sealed class TournamentRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal EntryFee { get; set; }

    public int MaxPlayers { get; set; }

    public decimal[] PrizePercents { get; set; } = [];

    public string Status { get; set; } = string.Empty;

    public Guid? FinishRequestedBy { get; set; }

    public Guid? FinishDecidedBy { get; set; }

    public DateTimeOffset? FinishDecidedAt { get; set; }

    /// <summary>Her güncellemede artar; satıra dokunarak eşzamanlı kayıt/geri çekilmeyi xmin ile serileştirir.</summary>
    public int Revision { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class TournamentEntryRow
{
    public Guid TenantId { get; set; }

    public Guid RegistrationId { get; set; }

    public Guid TournamentId { get; set; }

    public Guid PlayerId { get; set; }

    public DateTimeOffset RegisteredAt { get; set; }

    public DateTimeOffset? WithdrawnAt { get; set; }

    public decimal? Score { get; set; }
}

internal sealed class TournamentPrizeRow
{
    public Guid TenantId { get; set; }

    public Guid TournamentId { get; set; }

    public int Place { get; set; }

    public Guid PlayerId { get; set; }

    public decimal Amount { get; set; }
}
