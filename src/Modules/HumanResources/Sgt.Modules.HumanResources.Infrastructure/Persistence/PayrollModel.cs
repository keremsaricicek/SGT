using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

public sealed partial class HrDbContext
{
    internal DbSet<PayrollRatesRow> PayrollRates => Set<PayrollRatesRow>();

    internal DbSet<AdvanceRow> Advances => Set<AdvanceRow>();

    internal DbSet<DeductionRow> Deductions => Set<DeductionRow>();

    internal DbSet<TroncPoolRow> TroncPools => Set<TroncPoolRow>();

    internal DbSet<TroncShareRow> TroncShares => Set<TroncShareRow>();

    internal DbSet<PayrollRunRow> PayrollRuns => Set<PayrollRunRow>();

    internal DbSet<PayrollLineRow> PayrollLines => Set<PayrollLineRow>();

    internal DbSet<AdvanceRecoveryRow> AdvanceRecoveries => Set<AdvanceRecoveryRow>();

    internal DbSet<DeductionLinkRow> DeductionLinks => Set<DeductionLinkRow>();

    internal DbSet<TroncLinkRow> TroncLinks => Set<TroncLinkRow>();

    internal DbSet<OvertimeLinkRow> OvertimeLinks => Set<OvertimeLinkRow>();

    internal DbSet<PayrollDeferralRow> PayrollDeferrals => Set<PayrollDeferralRow>();

    internal DbSet<PayrollCancellationRow> PayrollCancellations => Set<PayrollCancellationRow>();

    private static void ConfigurePayroll(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PayrollRatesRow>(e =>
        {
            e.ToTable("payroll_rates");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => r.TenantId).IsUnique().HasFilter("status = 'Pending'").HasDatabaseName("ux_payroll_rates_one_pending");
            e.Property(r => r.OvertimeMultiplier).HasPrecision(5, 2);
            e.Property(r => r.IncomeTaxPercent).HasPrecision(5, 2);
            e.Property(r => r.EmployeeSocialPercent).HasPrecision(5, 2);
            e.Property(r => r.EmployerSocialPercent).HasPrecision(5, 2);
            e.Property(r => r.MonthlyHoursDivisor).HasPrecision(6, 2);
            e.Property(r => r.MaxAdvancePercent).HasPrecision(5, 2);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<AdvanceRow>(e =>
        {
            e.ToTable("advances");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Currency).HasMaxLength(3);
            e.Property(r => r.Amount).HasPrecision(18, 2);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<DeductionRow>(e =>
        {
            e.ToTable("deductions");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Currency).HasMaxLength(3);
            e.Property(r => r.Amount).HasPrecision(18, 2);
            e.Property(r => r.Label).HasMaxLength(100);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<TroncPoolRow>(e =>
        {
            e.ToTable("tronc_pools");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.Property(r => r.Currency).HasMaxLength(3);
            e.Property(r => r.Total).HasPrecision(18, 2);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<TroncShareRow>(e =>
        {
            e.ToTable("tronc_shares");
            e.HasKey(r => new { r.TenantId, r.PoolId, r.EmployeeId });
            e.HasOne<TroncPoolRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.PoolId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Weight).HasPrecision(12, 2);
            e.Property(r => r.Amount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<PayrollRunRow>(e =>
        {
            e.ToTable("payroll_runs");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Year, r.Month }).IsUnique().HasFilter("status IN ('Pending','Approved')").HasDatabaseName("ux_payroll_runs_one_active_period");
            e.HasOne<PayrollRatesRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RatesId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.PaidTerminal).HasMaxLength(100);
            e.Property(r => r.PaidReasonCode).HasMaxLength(50);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<PayrollLineRow>(e =>
        {
            e.ToTable("payroll_lines");
            e.HasKey(r => new { r.TenantId, r.RunId, r.LineNo });
            e.HasOne<PayrollRunRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RunId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.EmployeeNumber).HasMaxLength(20);
            e.Property(r => r.Currency).HasMaxLength(3);
            foreach (var money in new[] { nameof(PayrollLineRow.Gross), nameof(PayrollLineRow.OvertimePay), nameof(PayrollLineRow.TroncPay), nameof(PayrollLineRow.AdvanceDeduction),
                nameof(PayrollLineRow.OtherDeduction), nameof(PayrollLineRow.IncomeTax), nameof(PayrollLineRow.EmployeeSocial), nameof(PayrollLineRow.EmployerSocial), nameof(PayrollLineRow.Net) })
            {
                e.Property(money).HasPrecision(18, 2);
            }
        });

        modelBuilder.Entity<AdvanceRecoveryRow>(e =>
        {
            e.ToTable("payroll_advance_recoveries");
            e.HasKey(r => new { r.TenantId, r.AdvanceId, r.InstallmentNo });
            e.HasIndex(r => new { r.TenantId, r.RunId });
            e.HasOne<AdvanceRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.AdvanceId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PayrollRunRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RunId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Amount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<DeductionLinkRow>(e =>
        {
            e.ToTable("payroll_deduction_links");
            e.HasKey(r => new { r.TenantId, r.DeductionId });
            e.HasIndex(r => new { r.TenantId, r.RunId });
            e.HasOne<DeductionRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.DeductionId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PayrollRunRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RunId }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TroncLinkRow>(e =>
        {
            e.ToTable("payroll_tronc_links");
            e.HasKey(r => new { r.TenantId, r.PoolId });
            e.HasIndex(r => new { r.TenantId, r.RunId });
            e.HasOne<TroncPoolRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.PoolId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PayrollRunRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RunId }).OnDelete(DeleteBehavior.Restrict);
        });

        // Ertelenen kalemler (denetim F2): koşuyla birlikte sabitlenir, append-only (tetikleyici migration'da).
        modelBuilder.Entity<PayrollDeferralRow>(e =>
        {
            e.ToTable("payroll_deferrals", t => t.HasCheckConstraint("ck_payroll_deferrals_values", "kind IN ('Advance','Deduction') AND reason IN ('NoContract','NegativeNet') AND amount > 0 AND installment_no >= 0 AND currency IN ('TRY','EUR','GBP','USD')"));
            e.HasKey(r => new { r.TenantId, r.RunId, r.Kind, r.ItemId });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId }); // personel bazlı erteleme sorguları
            e.HasOne<PayrollRunRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RunId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Kind).HasMaxLength(10);
            e.Property(r => r.Reason).HasMaxLength(20);
            e.Property(r => r.EmployeeNumber).HasMaxLength(20);
            e.Property(r => r.Currency).HasMaxLength(3);
            e.Property(r => r.Amount).HasPrecision(18, 2);
        });

        // Onaylı avans/kesinti iptali (dört göz). Kalem satırı değişmez; iptal ayrı kayıttır.
        modelBuilder.Entity<PayrollCancellationRow>(e =>
        {
            e.ToTable("payroll_item_cancellations", t =>
            {
                t.HasCheckConstraint("ck_payroll_item_cancellations_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_payroll_item_cancellations_values", "item_kind IN ('Advance','Deduction') AND remaining > 0 AND currency IN ('TRY','EUR','GBP','USD')");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.ItemKind, r.ItemId }).IsUnique().HasFilter("status IN ('Pending','Approved')").HasDatabaseName("ux_payroll_item_cancellations_one_active");
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.ItemKind).HasMaxLength(10);
            e.Property(r => r.Currency).HasMaxLength(3);
            e.Property(r => r.Remaining).HasPrecision(18, 2);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<OvertimeLinkRow>(e =>
        {
            e.ToTable("payroll_overtime_links");
            e.HasKey(r => new { r.TenantId, r.OvertimeId });
            e.HasIndex(r => new { r.TenantId, r.RunId });
            e.HasOne<OvertimeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.OvertimeId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PayrollRunRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RunId }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class PayrollRatesRow : DecisionRow
{
    public decimal OvertimeMultiplier { get; set; }

    public decimal IncomeTaxPercent { get; set; }

    public decimal EmployeeSocialPercent { get; set; }

    public decimal EmployerSocialPercent { get; set; }

    public decimal MonthlyHoursDivisor { get; set; }

    public bool TroncTaxable { get; set; }

    public decimal MaxAdvancePercent { get; set; }
}

internal sealed class AdvanceRow : DecisionRow
{
    public Guid EmployeeId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public int Installments { get; set; }

    public int FirstYear { get; set; }

    public int FirstMonth { get; set; }
}

internal sealed class DeductionRow : DecisionRow
{
    public Guid EmployeeId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public string Label { get; set; } = string.Empty;
}

internal sealed class TroncPoolRow : DecisionRow
{
    public DateOnly BusinessDate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Total { get; set; }
}

internal sealed class TroncShareRow
{
    public Guid TenantId { get; set; }

    public Guid PoolId { get; set; }

    public Guid EmployeeId { get; set; }

    public decimal Weight { get; set; }

    public decimal Amount { get; set; }
}

internal sealed class PayrollRunRow : DecisionRow
{
    public int Year { get; set; }

    public int Month { get; set; }

    public Guid RatesId { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public Guid? PaidBy { get; set; }

    public string? PaidTerminal { get; set; }

    public string? PaidReasonCode { get; set; }

    public Guid? PaidCorrelationId { get; set; }
}

internal sealed class PayrollLineRow
{
    public Guid TenantId { get; set; }

    public Guid RunId { get; set; }

    public int LineNo { get; set; }

    public Guid EmployeeId { get; set; }

    public string EmployeeNumber { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Gross { get; set; }

    public int OvertimeMinutes { get; set; }

    public decimal OvertimePay { get; set; }

    public decimal TroncPay { get; set; }

    public decimal AdvanceDeduction { get; set; }

    public decimal OtherDeduction { get; set; }

    public decimal IncomeTax { get; set; }

    public decimal EmployeeSocial { get; set; }

    public decimal EmployerSocial { get; set; }

    public decimal Net { get; set; }
}

internal sealed class AdvanceRecoveryRow
{
    public Guid TenantId { get; set; }

    public Guid AdvanceId { get; set; }

    public int InstallmentNo { get; set; }

    public Guid RunId { get; set; }

    public Guid EmployeeId { get; set; }

    public decimal Amount { get; set; }
}

internal sealed class DeductionLinkRow
{
    public Guid TenantId { get; set; }

    public Guid DeductionId { get; set; }

    public Guid RunId { get; set; }
}

internal sealed class TroncLinkRow
{
    public Guid TenantId { get; set; }

    public Guid PoolId { get; set; }

    public Guid RunId { get; set; }
}

internal sealed class OvertimeLinkRow
{
    public Guid TenantId { get; set; }

    public Guid OvertimeId { get; set; }

    public Guid RunId { get; set; }
}

internal sealed class PayrollDeferralRow
{
    public Guid TenantId { get; set; }

    public Guid RunId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public Guid ItemId { get; set; }

    public int InstallmentNo { get; set; }

    public Guid EmployeeId { get; set; }

    public string EmployeeNumber { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string Reason { get; set; } = string.Empty;
}

internal sealed class PayrollCancellationRow : DecisionRow
{
    public string ItemKind { get; set; } = string.Empty;

    public Guid ItemId { get; set; }

    public Guid EmployeeId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Remaining { get; set; }
}
