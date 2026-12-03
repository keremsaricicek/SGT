using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

public sealed partial class FinanceDbContext
{
    internal DbSet<MarkerRow> Markers => Set<MarkerRow>();

    internal DbSet<CryptoPurchaseRow> CryptoPurchases => Set<CryptoPurchaseRow>();

    // Marker ve kripto (Spec 018). Başlıkta karardan sonra alan değişmez (marker'da yalnız geri ödeme sayaçları); kurallar migration'daki tetikleyicilerde.
    private static void ConfigureMarkersCrypto(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MarkerRow>(e =>
        {
            e.ToTable("markers", t =>
            {
                t.HasCheckConstraint("ck_markers_amount", "amount > 0");
                t.HasCheckConstraint("ck_markers_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_markers_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_markers_pending", "(status = 'Pending') = (decided_by IS NULL)");
                t.HasCheckConstraint("ck_markers_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                t.HasCheckConstraint("ck_markers_repaid", "repaid_amount >= 0 AND repaid_amount <= amount AND repayments_count >= 0 AND (repaid_amount = 0) = (repayments_count = 0)");
                t.HasCheckConstraint("ck_markers_repaid_status", "repaid_amount = 0 OR status = 'Approved'");
                t.HasCheckConstraint("ck_markers_issue_transaction", "(status = 'Approved') = (issue_transaction_id IS NOT NULL)");
            });
            e.HasKey(m => new { m.TenantId, m.Id });
            e.Property(m => m.Id).ValueGeneratedNever();
            e.Property(m => m.Currency).HasColumnType("character(3)");
            e.Property(m => m.Amount).HasPrecision(18, 2);
            e.Property(m => m.RepaidAmount).HasPrecision(18, 2);
            e.Property(m => m.DueDate).HasColumnType("date");
            e.Property(m => m.Note).HasMaxLength(1000);
            e.Property(m => m.Status).HasMaxLength(10);
            e.Property(m => m.Terminal).HasMaxLength(100);
            e.Property(m => m.ReasonCode).HasMaxLength(50);
            e.Property(m => m.DecisionTerminal).HasMaxLength(100);
            e.Property(m => m.DecisionReasonCode).HasMaxLength(50);
            e.Property(m => m.Version).IsRowVersion();
            e.HasIndex(m => new { m.TenantId, m.RequestedAt, m.Id });
            e.HasIndex(m => new { m.TenantId, m.PlayerId, m.RequestedAt });
            e.HasIndex(m => new { m.TenantId, m.ShiftId });
            e.HasIndex(m => new { m.TenantId, m.DueDate }).HasFilter("status = 'Approved' AND repaid_amount < amount");
            e.HasMany(m => m.Repayments).WithOne().HasForeignKey(r => new { r.TenantId, r.MarkerId });
        });

        modelBuilder.Entity<MarkerRepaymentRow>(e =>
        {
            e.ToTable("marker_repayments", t =>
            {
                t.HasCheckConstraint("ck_marker_repayments_amount", "amount > 0");
                t.HasCheckConstraint("ck_marker_repayments_instrument", "instrument IN ('Cash','Chips')");
                t.HasCheckConstraint("ck_marker_repayments_outstanding", "outstanding_after >= 0");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Instrument).HasMaxLength(10);
            e.Property(r => r.Amount).HasPrecision(18, 2);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.OutstandingAfter).HasPrecision(18, 2);
            e.HasIndex(r => new { r.TenantId, r.MarkerId });
            e.HasIndex(r => new { r.TenantId, r.ShiftId });
            // Geri ödeme tek bir defter işlemine bağlıdır (UNIQUE) ve o işlem vardır (FK); tür/oyuncu/tutar eşleşmesini tetikleyici denetler.
            e.HasIndex(r => new { r.TenantId, r.TransactionId }).IsUnique();
            e.HasOne<PlayerAccountTransactionRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.TransactionId }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CryptoPurchaseRow>(e =>
        {
            e.ToTable("crypto_purchases", t =>
            {
                t.HasCheckConstraint("ck_crypto_purchases_amounts", "crypto_amount > 0 AND rate > 0 AND amount > 0 AND try_equivalent > 0 AND (approved_try_equivalent IS NULL OR approved_try_equivalent > 0)");
                t.HasCheckConstraint("ck_crypto_purchases_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_crypto_purchases_target", "target IN ('Chips','Plaque')");
                t.HasCheckConstraint("ck_crypto_purchases_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_crypto_purchases_pending", "(status = 'Pending') = (decided_by IS NULL)");
                t.HasCheckConstraint("ck_crypto_purchases_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                t.HasCheckConstraint("ck_crypto_purchases_transaction", "(status = 'Approved') = (transaction_id IS NOT NULL AND approved_try_equivalent IS NOT NULL)");
                t.HasCheckConstraint("ck_crypto_purchases_reference", "tx_reference IS NULL OR (length(tx_reference) BETWEEN 1 AND 100 AND tx_reference = upper(btrim(tx_reference)))");
            });
            e.HasKey(p => new { p.TenantId, p.Id });
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Property(p => p.Target).HasMaxLength(10);
            e.Property(p => p.Network).HasMaxLength(20);
            e.Property(p => p.TxReference).HasMaxLength(100);
            e.Property(p => p.CryptoAmount).HasPrecision(28, 8);
            e.Property(p => p.Rate).HasPrecision(28, 8);
            e.Property(p => p.Currency).HasColumnType("character(3)");
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.Property(p => p.TryEquivalent).HasPrecision(18, 2);
            e.Property(p => p.ApprovedTryEquivalent).HasPrecision(18, 2);
            e.Property(p => p.Status).HasMaxLength(10);
            e.Property(p => p.Terminal).HasMaxLength(100);
            e.Property(p => p.ReasonCode).HasMaxLength(50);
            e.Property(p => p.DecisionTerminal).HasMaxLength(100);
            e.Property(p => p.DecisionReasonCode).HasMaxLength(50);
            e.Property(p => p.Version).IsRowVersion();
            e.HasIndex(p => new { p.TenantId, p.Network, p.TxReference }).IsUnique().HasFilter("tx_reference IS NOT NULL");
            e.HasIndex(p => new { p.TenantId, p.RequestedAt, p.Id });
            e.HasIndex(p => new { p.TenantId, p.PlayerId, p.RequestedAt });
            e.HasIndex(p => new { p.TenantId, p.ShiftId });
        });
    }
}

internal sealed class MarkerRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid PlayerId { get; set; }

    public Guid ShiftId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public DateOnly DueDate { get; set; }

    /// <summary>Serbest metin (gerekçe): kişisel veya sağlık verisi yazılmaz.</summary>
    public string Note { get; set; } = string.Empty;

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

    public Guid? IssueTransactionId { get; set; }

    /// <summary>Geri ödeme toplamı (yalnız artar; tetikleyici satırların toplamıyla eşitliği denetler).</summary>
    public decimal RepaidAmount { get; set; }

    public int RepaymentsCount { get; set; }

    public uint Version { get; set; }

    public List<MarkerRepaymentRow> Repayments { get; set; } = [];
}

internal sealed class MarkerRepaymentRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid MarkerId { get; set; }

    public Guid TransactionId { get; set; }

    public string Instrument { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    /// <summary>Ödeme anındaki kalan borç; tekrar istekte bu saklanan değer döner.</summary>
    public decimal OutstandingAfter { get; set; }

    public Guid ShiftId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public Guid Actor { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

internal sealed class CryptoPurchaseRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid PlayerId { get; set; }

    public Guid ShiftId { get; set; }

    public string Target { get; set; } = string.Empty;

    public string Network { get; set; } = string.Empty;

    /// <summary>İşlem referansı: kırpılmış ve BÜYÜK HARF (kolon CHECK'i); (tenant, ağ, referans) kısmi UNIQUE.</summary>
    public string? TxReference { get; set; }

    public decimal CryptoAmount { get; set; }

    public decimal Rate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public decimal TryEquivalent { get; set; }

    public decimal? ApprovedTryEquivalent { get; set; }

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

    public Guid? TransactionId { get; set; }

    public uint Version { get; set; }
}
