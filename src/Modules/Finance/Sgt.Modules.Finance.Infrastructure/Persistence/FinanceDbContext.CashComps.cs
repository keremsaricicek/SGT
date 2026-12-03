using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

public sealed partial class FinanceDbContext
{
    internal DbSet<CashCompPayoutRow> CashCompPayouts => Set<CashCompPayoutRow>();

    // Nakit comp bekleyen ödemeleri (Spec 022 KK5). Kayıt silinmez; değer alanları değişmez (tetikleyici migration'da).
    private static void ConfigureCashComps(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CashCompPayoutRow>(e =>
        {
            e.ToTable("cash_comp_payouts", t =>
            {
                t.HasCheckConstraint("ck_cash_comp_payouts_amount", "amount > 0 AND try_amount > 0 AND try_rate > 0");
                t.HasCheckConstraint("ck_cash_comp_payouts_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_cash_comp_payouts_kind", "kind IN ('Cashback','Cash')");
                t.HasCheckConstraint("ck_cash_comp_payouts_status", "status IN ('Pending')");
            });
            e.HasKey(p => new { p.TenantId, p.CompId });
            e.HasIndex(p => new { p.TenantId, p.Status, p.GrantedAt });
            e.Property(p => p.Kind).HasMaxLength(10);
            e.Property(p => p.Currency).HasColumnType("character(3)");
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.Property(p => p.TryRate).HasPrecision(18, 6);
            e.Property(p => p.TryAmount).HasPrecision(18, 2);
            e.Property(p => p.Status).HasMaxLength(10);
            e.Property(p => p.Terminal).HasMaxLength(100);
            e.Property(p => p.ReasonCode).HasMaxLength(50);
        });
    }
}

internal sealed class CashCompPayoutRow
{
    public Guid TenantId { get; set; }

    public Guid CompId { get; set; }

    public Guid PlayerId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public decimal TryRate { get; set; }

    public decimal TryAmount { get; set; }

    public Guid? ApprovedBy { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset GrantedAt { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public string Status { get; set; } = "Pending";
}
