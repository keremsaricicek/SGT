using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Slot.Infrastructure.Persistence;

/// <summary>Handpay, slot sayımı, oyuncu oturumu ve kaynak entegrasyonu tabloları (Spec 060–063). Tetikleyiciler migration'dadır.</summary>
public sealed partial class SlotDbContext
{
    private const string Currencies = "('TRY','EUR','GBP','USD')";

    internal DbSet<HandpayRow> Handpays => Set<HandpayRow>();

    internal DbSet<TitoTicketRow> TitoTickets => Set<TitoTicketRow>();

    internal DbSet<DropCountRow> DropCounts => Set<DropCountRow>();

    internal DbSet<DropReversalRow> DropReversals => Set<DropReversalRow>();

    internal DbSet<SessionRow> Sessions => Set<SessionRow>();

    internal DbSet<VendorMapRow> VendorMaps => Set<VendorMapRow>();

    internal DbSet<SourceIngestRow> SourceIngests => Set<SourceIngestRow>();

    private static void ConfigureOps(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HandpayRow>(e =>
        {
            e.ToTable("handpays", t =>
            {
                t.HasCheckConstraint("ck_handpays_status", "status IN ('Pending','Approved','Rejected','Paid')");
                t.HasCheckConstraint("ck_handpays_kind", "kind IN ('Jackpot','CancelCredit')");
                t.HasCheckConstraint("ck_handpays_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_handpays_amounts", "gross_amount > 0 AND tax_percent >= 0 AND tax_percent < 100 AND tax_amount >= 0 AND tax_amount < gross_amount");
                t.HasCheckConstraint("ck_handpays_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                t.HasCheckConstraint("ck_handpays_decision", "(status = 'Pending') = (decided_by IS NULL AND decided_at IS NULL AND decided_terminal IS NULL AND decided_reason_code IS NULL AND decided_correlation_id IS NULL)");
                t.HasCheckConstraint("ck_handpays_paid", "(status = 'Paid') = (paid_at IS NOT NULL)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Status, r.RequestedAt });
            e.Property(r => r.AssetNumber).HasMaxLength(30);
            e.Property(r => r.Kind).HasMaxLength(12);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.GrossAmount).HasPrecision(18, 2);
            e.Property(r => r.TaxPercent).HasPrecision(5, 2);
            e.Property(r => r.TaxAmount).HasPrecision(18, 2);
            e.Property(r => r.Note).HasMaxLength(500);
            e.Property(r => r.Status).HasMaxLength(10);
            e.Property(r => r.RequestedTerminal).HasMaxLength(100);
            e.Property(r => r.RequestedReasonCode).HasMaxLength(50);
            e.Property(r => r.DecidedTerminal).HasMaxLength(100);
            e.Property(r => r.DecidedReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<TitoTicketRow>(e =>
        {
            e.ToTable("tito_tickets", t =>
            {
                t.HasCheckConstraint("ck_tito_tickets_status", "status IN ('Issued','VoidPending','Voided','RedeemApproval','RedeemPending','Redeemed','RedeemedAtMachine','Expired')");
                t.HasCheckConstraint("ck_tito_tickets_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_tito_tickets_amount", "amount > 0 AND expires_at > issued_at");
                t.HasCheckConstraint("ck_tito_tickets_validation", "validation_number ~ '^[0-9]{8,24}$'");
                t.HasCheckConstraint("ck_tito_tickets_redeem_four_eyes", "redeem_decided_by IS NULL OR (redeem_decided_by <> redeem_by AND redeem_decided_by <> issued_by)");
                t.HasCheckConstraint("ck_tito_tickets_redeem_not_issuer", "redeem_by IS NULL OR redeem_by <> issued_by");
                t.HasCheckConstraint("ck_tito_tickets_void_four_eyes", "void_decided_by IS NULL OR void_decided_by <> void_requested_by");
                t.HasCheckConstraint("ck_tito_tickets_state_fields", "(status = 'Redeemed') = (paid_at IS NOT NULL) AND (status = 'RedeemedAtMachine') = (machine_asset IS NOT NULL) AND (status = 'Expired') = (expired_at IS NOT NULL)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.ValidationNumber }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.Status, r.IssuedAt });
            e.HasIndex(r => new { r.TenantId, r.Status, r.ExpiresAt });
            e.Property(r => r.ValidationNumber).HasMaxLength(24);
            e.Property(r => r.AssetNumber).HasMaxLength(30);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.Amount).HasPrecision(18, 2);
            e.Property(r => r.Status).HasMaxLength(20);
            e.Property(r => r.IssueTerminal).HasMaxLength(100);
            e.Property(r => r.IssueReasonCode).HasMaxLength(50);
            e.Property(r => r.RedeemTerminal).HasMaxLength(100);
            e.Property(r => r.RedeemReasonCode).HasMaxLength(50);
            e.Property(r => r.MachineAsset).HasMaxLength(30);
            e.Property(r => r.VoidNote).HasMaxLength(500);
            e.Property(r => r.VoidTerminal).HasMaxLength(100);
            e.Property(r => r.VoidReasonCode).HasMaxLength(50);
            e.Property(r => r.VoidDecidedTerminal).HasMaxLength(100);
            e.Property(r => r.VoidDecidedReasonCode).HasMaxLength(50);
            e.Property(r => r.RedeemDecidedTerminal).HasMaxLength(100);
            e.Property(r => r.RedeemDecidedReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<DropCountRow>(e =>
        {
            e.ToTable("drop_counts", t =>
            {
                t.HasCheckConstraint("ck_drop_counts_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_drop_counts_amounts", "counted >= 0 AND meter_drop >= 0 AND (previous_meter_drop IS NULL OR previous_meter_drop >= 0)");
                t.HasCheckConstraint("ck_drop_counts_variance", "(previous_meter_drop IS NULL) = (variance IS NULL) AND (variance IS NOT NULL OR NOT over_threshold)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.MachineId, r.CountedAt });
            e.Property(r => r.AssetNumber).HasMaxLength(30);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.Counted).HasPrecision(18, 2);
            e.Property(r => r.MeterDrop).HasPrecision(18, 2);
            e.Property(r => r.PreviousMeterDrop).HasPrecision(18, 2);
            e.Property(r => r.Variance).HasPrecision(18, 2);
            e.Property(r => r.Note).HasMaxLength(500);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<DropReversalRow>(e =>
        {
            e.ToTable("drop_count_reversals", t =>
            {
                t.HasCheckConstraint("ck_drop_reversals_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_drop_reversals_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                t.HasCheckConstraint("ck_drop_reversals_decision", "(status = 'Pending') = (decided_by IS NULL AND decided_at IS NULL AND decided_terminal IS NULL AND decided_reason_code IS NULL AND decided_correlation_id IS NULL)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.CountId }).IsUnique().HasFilter("status <> 'Rejected'");
            e.HasIndex(r => new { r.TenantId, r.Status, r.RequestedAt });
            e.HasOne<DropCountRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.CountId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Note).HasMaxLength(500);
            e.Property(r => r.Status).HasMaxLength(10);
            e.Property(r => r.RequestedTerminal).HasMaxLength(100);
            e.Property(r => r.RequestedReasonCode).HasMaxLength(50);
            e.Property(r => r.DecidedTerminal).HasMaxLength(100);
            e.Property(r => r.DecidedReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<SessionRow>(e =>
        {
            e.ToTable("slot_sessions", t =>
            {
                t.HasCheckConstraint("ck_slot_sessions_currency", $"currency IN {Currencies}");
                t.HasCheckConstraint("ck_slot_sessions_start", "start_coin_in >= 0 AND start_coin_out >= 0 AND start_jackpot >= 0 AND start_games >= 0 AND start_drop >= 0 AND theoretical_hold BETWEEN 0 AND 100");
                t.HasCheckConstraint("ck_slot_sessions_end", "(ended_at IS NULL) = (end_coin_in IS NULL AND end_coin_out IS NULL AND end_jackpot IS NULL AND end_games IS NULL AND end_drop IS NULL AND end_actor_id IS NULL AND end_terminal IS NULL AND end_reason_code IS NULL AND end_correlation_id IS NULL)");
                t.HasCheckConstraint("ck_slot_sessions_monotonic", "ended_at IS NULL OR (end_coin_in >= start_coin_in AND end_coin_out >= start_coin_out AND end_jackpot >= start_jackpot AND end_games >= start_games AND ended_at >= started_at)");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.MachineId }).IsUnique().HasFilter("ended_at IS NULL");
            e.HasIndex(r => new { r.TenantId, r.PlayerId }).IsUnique().HasFilter("ended_at IS NULL");
            e.HasIndex(r => new { r.TenantId, r.PlayerId, r.StartedAt });
            e.Property(r => r.AssetNumber).HasMaxLength(30);
            e.Property(r => r.Currency).HasColumnType("character(3)");
            e.Property(r => r.TheoreticalHold).HasPrecision(5, 2);
            foreach (var p in new[] { nameof(SessionRow.StartCoinIn), nameof(SessionRow.StartCoinOut), nameof(SessionRow.StartJackpot), nameof(SessionRow.StartDrop), nameof(SessionRow.EndCoinIn), nameof(SessionRow.EndCoinOut), nameof(SessionRow.EndJackpot), nameof(SessionRow.EndDrop) })
            {
                e.Property(p).HasPrecision(18, 2);
            }

            e.Property(r => r.StartTerminal).HasMaxLength(100);
            e.Property(r => r.StartReasonCode).HasMaxLength(50);
            e.Property(r => r.EndTerminal).HasMaxLength(100);
            e.Property(r => r.EndReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<VendorMapRow>(e =>
        {
            e.ToTable("vendor_machine_maps");
            e.HasKey(r => new { r.TenantId, r.Source, r.VendorMachineId });
            e.Property(r => r.Source).HasMaxLength(30);
            e.Property(r => r.VendorMachineId).HasMaxLength(60);
            e.Property(r => r.AssetNumber).HasMaxLength(30);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<SourceIngestRow>(e =>
        {
            e.ToTable("source_ingests");
            e.HasKey(r => new { r.TenantId, r.Source, r.Reference });
            e.Property(r => r.Source).HasMaxLength(30);
            e.Property(r => r.Reference).HasMaxLength(200);
        });
    }
}

internal sealed class HandpayRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string AssetNumber { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal GrossAmount { get; set; }

    public decimal TaxPercent { get; set; }

    public decimal TaxAmount { get; set; }

    public Guid? PlayerId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string Note { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public string RequestedTerminal { get; set; } = string.Empty;

    public string RequestedReasonCode { get; set; } = string.Empty;

    public Guid RequestedCorrelationId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecidedTerminal { get; set; }

    public string? DecidedReasonCode { get; set; }

    public Guid? DecidedCorrelationId { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class DropCountRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid MachineId { get; set; }

    public string AssetNumber { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public DateOnly BusinessDate { get; set; }

    public decimal Counted { get; set; }

    public decimal MeterDrop { get; set; }

    public decimal? PreviousMeterDrop { get; set; }

    public decimal? Variance { get; set; }

    public bool OverThreshold { get; set; }

    public string Note { get; set; } = string.Empty;

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset CountedAt { get; set; }
}

internal sealed class DropReversalRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid CountId { get; set; }

    public string Note { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public string RequestedTerminal { get; set; } = string.Empty;

    public string RequestedReasonCode { get; set; } = string.Empty;

    public Guid RequestedCorrelationId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecidedTerminal { get; set; }

    public string? DecidedReasonCode { get; set; }

    public Guid? DecidedCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class SessionRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid PlayerId { get; set; }

    public Guid MachineId { get; set; }

    public string AssetNumber { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal TheoreticalHold { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public decimal StartCoinIn { get; set; }

    public decimal StartCoinOut { get; set; }

    public decimal StartJackpot { get; set; }

    public long StartGames { get; set; }

    public decimal StartDrop { get; set; }

    public Guid StartActorId { get; set; }

    public string StartTerminal { get; set; } = string.Empty;

    public string StartReasonCode { get; set; } = string.Empty;

    public Guid StartCorrelationId { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public decimal? EndCoinIn { get; set; }

    public decimal? EndCoinOut { get; set; }

    public decimal? EndJackpot { get; set; }

    public long? EndGames { get; set; }

    public decimal? EndDrop { get; set; }

    public Guid? EndActorId { get; set; }

    public string? EndTerminal { get; set; }

    public string? EndReasonCode { get; set; }

    public Guid? EndCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class VendorMapRow
{
    public Guid TenantId { get; set; }

    public string Source { get; set; } = string.Empty;

    public string VendorMachineId { get; set; } = string.Empty;

    public string AssetNumber { get; set; } = string.Empty;

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset MappedAt { get; set; }
}

internal sealed class SourceIngestRow
{
    public Guid TenantId { get; set; }

    public string Source { get; set; } = string.Empty;

    public string Reference { get; set; } = string.Empty;

    public DateTimeOffset IngestedAt { get; set; }
}

internal sealed class TitoTicketRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string ValidationNumber { get; set; } = string.Empty;

    public string AssetNumber { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public DateTimeOffset IssuedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public Guid IssuedBy { get; set; }

    public string IssueTerminal { get; set; } = string.Empty;

    public string IssueReasonCode { get; set; } = string.Empty;

    public Guid IssueCorrelationId { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? RedeemBy { get; set; }

    public string? RedeemTerminal { get; set; }

    public string? RedeemReasonCode { get; set; }

    public Guid? RedeemCorrelationId { get; set; }

    public DateTimeOffset? RedeemRequestedAt { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public string? MachineAsset { get; set; }

    public DateTimeOffset? MachineRedeemedAt { get; set; }

    public string? VoidNote { get; set; }

    public Guid? VoidRequestedBy { get; set; }

    public string? VoidTerminal { get; set; }

    public string? VoidReasonCode { get; set; }

    public Guid? VoidCorrelationId { get; set; }

    public string? VoidDecision { get; set; }

    public Guid? VoidDecidedBy { get; set; }

    public DateTimeOffset? VoidDecidedAt { get; set; }

    public string? VoidDecidedTerminal { get; set; }

    public string? VoidDecidedReasonCode { get; set; }

    public Guid? VoidDecidedCorrelationId { get; set; }

    public DateTimeOffset? ExpiredAt { get; set; }

    public string? RedeemDecision { get; set; }

    public Guid? RedeemDecidedBy { get; set; }

    public DateTimeOffset? RedeemDecidedAt { get; set; }

    public string? RedeemDecidedTerminal { get; set; }

    public string? RedeemDecidedReasonCode { get; set; }

    public Guid? RedeemDecidedCorrelationId { get; set; }

    public uint Version { get; set; }
}
