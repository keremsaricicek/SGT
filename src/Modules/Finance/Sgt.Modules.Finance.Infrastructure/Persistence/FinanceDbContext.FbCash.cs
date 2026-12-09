using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

public sealed partial class FinanceDbContext
{
    internal DbSet<FbCashReceiptRow> FbCashReceipts => Set<FbCashReceiptRow>();

    // F&B nakit tahsilatları (Spec 033 KK3): kayıt silinmez; yalnız Pending'den Applied'a tek yönlü karar alanları (tetikleyici migration'da).
    private static void ConfigureFbCash(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FbCashReceiptRow>(e =>
        {
            e.ToTable("fb_cash_receipts", t =>
            {
                t.HasCheckConstraint("ck_fb_cash_receipts_status", "status IN ('Pending','Applied','Rejected')");
                t.HasCheckConstraint("ck_fb_cash_receipts_flow",
                    "(status = 'Applied') = (shift_id IS NOT NULL AND resolved_at IS NOT NULL) AND (status = 'Rejected') = (error_code IS NOT NULL) AND (status <> 'Pending' OR resolved_at IS NULL)");
                t.HasCheckConstraint("ck_fb_cash_receipts_applied_value", $"status <> 'Applied' OR (amount > 0 AND currency IN {Currencies})");
            });
            e.HasKey(r => new { r.TenantId, r.PaymentId });
            e.HasIndex(r => new { r.TenantId, r.Status, r.ReceivedAt }); // durum filtreli liste ve bekleyen sayım
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.Amount).HasPrecision(18, 2);
            e.Property(r => r.Status).HasMaxLength(10);
            e.Property(r => r.ErrorCode).HasMaxLength(100);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.ResolvedTerminal).HasMaxLength(100);
            e.Property(r => r.ResolvedReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion(); // xmin: eşzamanlı iki uygulamada ikincisi 409 (ConcurrencyConflictException)
        });
    }
}

internal sealed class FbCashReceiptRow
{
    public Guid TenantId { get; set; }

    public Guid PaymentId { get; set; }

    public Guid TabId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>Pending | Applied | Rejected; karar alanları yalnız Pending'den çıkarken yazılır.</summary>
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
