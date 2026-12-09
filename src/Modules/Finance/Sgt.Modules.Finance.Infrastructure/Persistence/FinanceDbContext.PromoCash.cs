using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

public sealed partial class FinanceDbContext
{
    internal DbSet<PromoCashMovementRow> PromoCashMovements => Set<PromoCashMovementRow>();

    // Turnuva/free play nakit hareketleri (Loyalty olayları): kayıt silinmez; yalnız Pending'den Applied'a tek yönlü karar alanları (tetikleyici migration'da).
    private static void ConfigurePromoCash(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PromoCashMovementRow>(e =>
        {
            e.ToTable("promo_cash_movements", t =>
            {
                t.HasCheckConstraint("ck_promo_cash_movements_status", "status IN ('Pending','Applied','Rejected')");
                t.HasCheckConstraint("ck_promo_cash_movements_kind", "kind IN ('EntryFee','EntryFeeRefund','Prize','FreePlay') AND (kind <> 'FreePlay' OR (tournament_id IS NULL AND (status = 'Rejected' OR try_amount > 0))) AND (kind = 'FreePlay' OR try_amount IS NULL)");
                t.HasCheckConstraint("ck_promo_cash_movements_flow",
                    "(status = 'Pending' AND resolved_at IS NULL AND shift_id IS NULL AND error_code IS NULL AND kind <> 'FreePlay') "
                    + "OR (status = 'Applied' AND resolved_at IS NOT NULL AND error_code IS NULL AND ((kind = 'FreePlay' AND shift_id IS NULL) OR (kind <> 'FreePlay' AND shift_id IS NOT NULL))) "
                    + "OR (status = 'Rejected' AND error_code IS NOT NULL AND shift_id IS NULL)");
                t.HasCheckConstraint("ck_promo_cash_movements_applied_value", $"status = 'Rejected' OR (amount > 0 AND amount <= 10000000 AND currency IN {Currencies})");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Kind, r.SourceId }).IsUnique(); // aynı ödeme/ters kayıt için ikinci hareket yok (kaynak tekrar kararı)
            e.HasIndex(r => new { r.TenantId, r.Status, r.ReceivedAt }); // durum filtreli liste ve bekleyen sayım
            e.Property(r => r.Kind).HasMaxLength(20);
            e.Property(r => r.TryAmount).HasPrecision(18, 2);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.Amount).HasPrecision(18, 2);
            e.Property(r => r.Status).HasMaxLength(10);
            e.Property(r => r.ErrorCode).HasMaxLength(100);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.ResolvedTerminal).HasMaxLength(100);
            e.Property(r => r.ResolvedReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion(); // xmin: eşzamanlı iki uygulamada ikincisi 409
        });
    }
}

internal sealed class PromoCashMovementRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Kind { get; set; } = string.Empty;

    public Guid SourceId { get; set; }

    public Guid? TournamentId { get; set; }

    public Guid PlayerId { get; set; }

    public decimal? TryAmount { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? ShiftId { get; set; }

    public string? ErrorCode { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public Guid? ResolvedBy { get; set; }

    public string? ResolvedTerminal { get; set; }

    public string? ResolvedReasonCode { get; set; }

    public Guid? ResolvedCorrelationId { get; set; }

    public uint Version { get; set; }
}
