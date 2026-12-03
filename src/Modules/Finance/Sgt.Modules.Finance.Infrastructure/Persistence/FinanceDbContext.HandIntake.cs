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
            e.ToTable("rejected_hand_results", t => t.HasCheckConstraint("ck_rejected_hand_results_currency", $"currency IN {Currencies}"));
            e.HasKey(r => new { r.TenantId, r.RequestId });
            e.HasIndex(r => new { r.TenantId, r.RejectedAt });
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
}
