using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

public sealed partial class FinanceDbContext
{
    internal DbSet<RejectedHandRow> RejectedHands => Set<RejectedHandRow>();

    // Oyuncu hesabına işlenemeyen el sonuçları (Spec 019): değişmez kayıt; kimliği istek kimliğidir (tetikleyici migration'da).
    private static void ConfigureHandIntake(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RejectedHandRow>(e =>
        {
            e.ToTable("rejected_hand_results", t =>
            {
                t.HasCheckConstraint("ck_rejected_hand_results_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_rejected_hand_results_status", "status IN ('Retryable','Rejected','Applied')");
                t.HasCheckConstraint("ck_rejected_hand_results_resolved", "(status <> 'Retryable' OR resolved_at IS NULL) AND (status <> 'Applied' OR (resolved_at IS NOT NULL AND resolved_by IS NOT NULL))");
                t.HasCheckConstraint("ck_rejected_hand_results_kind", "kind IN ('Hand','Adjustment')");
                t.HasCheckConstraint("ck_rejected_hand_results_bet", "bet IS NULL OR bet > 0");
            });
            e.HasKey(r => new { r.TenantId, r.RequestId });
            e.HasIndex(r => new { r.TenantId, r.Status, r.RejectedAt }); // durum filtreli liste ve açık (Retryable) sayım
            e.Property(r => r.Status).HasMaxLength(10);
            e.Property(r => r.Kind).HasMaxLength(10);
            e.Property(r => r.Bet).HasPrecision(18, 2);
            e.Property(r => r.ResolvedTerminal).HasMaxLength(100);
            e.Property(r => r.ResolvedReasonCode).HasMaxLength(50);
            e.Property(r => r.TableCode).HasMaxLength(20);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.ChipDelta).HasPrecision(18, 2);
            e.Property(r => r.ErrorCode).HasMaxLength(100);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });
    }
}

internal sealed class RejectedHandRow
{
    public Guid TenantId { get; set; }

    public Guid RequestId { get; set; }

    public Guid PlayerId { get; set; }

    public string TableCode { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal ChipDelta { get; set; }

    public string ErrorCode { get; set; } = string.Empty;

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset RejectedAt { get; set; }

    /// <summary>Retryable (varsayılan başlangıç, geçici neden) | Rejected | Applied; karar alanları yalnız Retryable'dan çıkarken yazılır.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Hand (el sonucu) | Adjustment (chip getirme/çekme).</summary>
    public string Kind { get; set; } = "Hand";

    public decimal? Bet { get; set; }

    public Guid? ResolvedBy { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public string? ResolvedTerminal { get; set; }

    public string? ResolvedReasonCode { get; set; }

    public Guid? ResolvedCorrelationId { get; set; }
}
