using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Slot.Infrastructure.Persistence;

/// <summary>S Slot şeması. meter_readings ve meter_adjustments append-only'dir (DB tetikleyicisi UPDATE/DELETE'i reddeder).</summary>
public sealed partial class SlotDbContext(DbContextOptions<SlotDbContext> options) : DbContext(options)
{
    public const string Schema = "slot";

    internal DbSet<SlotMachineRow> Machines => Set<SlotMachineRow>();

    internal DbSet<MeterReadingRow> Readings => Set<MeterReadingRow>();

    internal DbSet<MeterAdjustmentRow> Adjustments => Set<MeterAdjustmentRow>();

    internal DbSet<IncidentRow> Incidents => Set<IncidentRow>();

    internal DbSet<StateCorrectionRow> StateCorrections => Set<StateCorrectionRow>();

    internal DbSet<AlertRow> Alerts => Set<AlertRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();
        ConfigureOps(modelBuilder);
        ConfigureProgressive(modelBuilder);

        modelBuilder.Entity<SlotMachineRow>(e =>
        {
            e.ToTable("machines");
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedNever();
            e.HasIndex(m => new { m.TenantId, m.AssetNumber }).IsUnique();
            e.Property(m => m.AssetNumber).HasMaxLength(30);
            e.Property(m => m.Location).HasMaxLength(100);
            e.Property(m => m.Brand).HasMaxLength(100);
            e.Property(m => m.Model).HasMaxLength(100);
            e.Property(m => m.Currency).HasMaxLength(3).IsFixedLength();
            e.Property(m => m.Denomination).HasPrecision(18, 4);
            e.Property(m => m.TheoreticalHoldPercent).HasPrecision(5, 2);
            e.Property(m => m.LastCoinIn).HasPrecision(18, 2);
            e.Property(m => m.LastCoinOut).HasPrecision(18, 2);
            e.Property(m => m.LastJackpot).HasPrecision(18, 2);
            e.Property(m => m.LastCashDrop).HasPrecision(18, 2);
            e.Property(m => m.Version).IsRowVersion();
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_machines_denomination", "denomination > 0");
                t.HasCheckConstraint("ck_machines_theoretical_hold", "theoretical_hold_percent BETWEEN 0 AND 100");
                t.HasCheckConstraint("ck_machines_currency", "currency IN ('TRY','EUR','GBP','USD')");
            });
        });

        modelBuilder.Entity<MeterReadingRow>(e =>
        {
            e.ToTable("meter_readings");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasIndex(r => new { r.TenantId, r.Reference }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.ReadAt });
            e.HasIndex(r => new { r.MachineId, r.ReadAt });
            e.Property(r => r.Method).HasMaxLength(10);
            e.Property(r => r.Reference).HasMaxLength(200);
            e.Property(r => r.Note).HasMaxLength(500);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            foreach (var p in new[] { nameof(MeterReadingRow.CoinIn), nameof(MeterReadingRow.CoinOut), nameof(MeterReadingRow.Jackpot), nameof(MeterReadingRow.CashDrop),
                nameof(MeterReadingRow.DeltaCoinIn), nameof(MeterReadingRow.DeltaCoinOut), nameof(MeterReadingRow.DeltaJackpot), nameof(MeterReadingRow.DeltaCashDrop) })
            {
                e.Property(p).HasPrecision(18, 2);
            }

            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_meter_readings_non_negative", "coin_in >= 0 AND coin_out >= 0 AND jackpot >= 0 AND cash_drop >= 0 AND games_played >= 0");
                t.HasCheckConstraint("ck_meter_readings_method", "method IN ('Manual','Import','Device')");
            });
        });

        modelBuilder.Entity<MeterAdjustmentRow>(e =>
        {
            e.ToTable("meter_adjustments");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasIndex(r => new { r.TenantId, r.Reference }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.BusinessDate });
            e.Property(r => r.Reference).HasMaxLength(200);
            e.Property(r => r.Note).HasMaxLength(500);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            foreach (var p in new[] { nameof(MeterAdjustmentRow.DeltaCoinIn), nameof(MeterAdjustmentRow.DeltaCoinOut), nameof(MeterAdjustmentRow.DeltaJackpot), nameof(MeterAdjustmentRow.DeltaCashDrop) })
            {
                e.Property(p).HasPrecision(18, 2);
            }
        });

        modelBuilder.Entity<IncidentRow>(e =>
        {
            e.ToTable("incidents");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasIndex(r => new { r.TenantId, r.Reference }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.MachineId, r.OpenedAt });
            e.Property(r => r.Kind).HasMaxLength(20);
            e.Property(r => r.Description).HasMaxLength(500);
            e.Property(r => r.Reference).HasMaxLength(200);
            e.Property(r => r.Resolution).HasMaxLength(500);
            e.Property(r => r.OpenedTerminal).HasMaxLength(100);
            e.Property(r => r.OpenedReasonCode).HasMaxLength(50);
            e.Property(r => r.ClosedTerminal).HasMaxLength(100);
            e.Property(r => r.ClosedReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
            e.ToTable(t => t.HasCheckConstraint("ck_incidents_kind", "kind IN ('Fault','Maintenance')"));
        });

        modelBuilder.Entity<StateCorrectionRow>(e =>
        {
            e.ToTable("state_corrections");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasIndex(r => new { r.TenantId, r.Reference }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.Status, r.RequestedAt });
            e.Property(r => r.Status).HasMaxLength(10);
            e.Property(r => r.Note).HasMaxLength(500);
            e.Property(r => r.Reference).HasMaxLength(200);
            e.Property(r => r.RequestedTerminal).HasMaxLength(100);
            e.Property(r => r.RequestedReasonCode).HasMaxLength(50);
            e.Property(r => r.DecidedTerminal).HasMaxLength(100);
            e.Property(r => r.DecidedReasonCode).HasMaxLength(50);
            foreach (var p in new[] { nameof(StateCorrectionRow.CoinIn), nameof(StateCorrectionRow.CoinOut), nameof(StateCorrectionRow.Jackpot), nameof(StateCorrectionRow.CashDrop), nameof(StateCorrectionRow.PrevCoinIn), nameof(StateCorrectionRow.PrevCoinOut), nameof(StateCorrectionRow.PrevJackpot), nameof(StateCorrectionRow.PrevCashDrop) })
            {
                e.Property(p).HasPrecision(18, 2);
            }

            e.Property(r => r.Version).IsRowVersion();
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_state_corrections_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_state_corrections_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                t.HasCheckConstraint(
                    "ck_state_corrections_decision",
                    "(status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decided_terminal IS NULL AND decided_reason_code IS NULL AND decided_correlation_id IS NULL) "
                    + "OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_terminal IS NOT NULL AND decided_reason_code IS NOT NULL AND decided_correlation_id IS NOT NULL)");
                t.HasCheckConstraint("ck_state_corrections_counters", "coin_in >= 0 AND coin_out >= 0 AND jackpot >= 0 AND games_played >= 0 AND cash_drop >= 0 AND machine_version >= 0");
                t.HasCheckConstraint(
                    "ck_state_corrections_prev_counters",
                    "(prev_coin_in IS NULL OR prev_coin_in >= 0) AND (prev_coin_out IS NULL OR prev_coin_out >= 0) AND (prev_jackpot IS NULL OR prev_jackpot >= 0) "
                    + "AND (prev_games_played IS NULL OR prev_games_played >= 0) AND (prev_cash_drop IS NULL OR prev_cash_drop >= 0)");
            });
        });

        modelBuilder.Entity<AlertRow>(e =>
        {
            e.ToTable("alerts");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasIndex(r => new { r.TenantId, r.RaisedAt });
            e.HasIndex(r => new { r.TenantId, r.MachineId, r.Kind }).IsUnique().HasFilter("acknowledged_at IS NULL");
            e.Property(r => r.Kind).HasMaxLength(30);
            e.Property(r => r.Detail).HasMaxLength(500);
            e.Property(r => r.Version).IsRowVersion();
        });
    }
}

internal sealed class SlotMachineRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string AssetNumber { get; set; } = string.Empty;

    public string Location { get; set; } = string.Empty;

    public string Brand { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public decimal Denomination { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal TheoreticalHoldPercent { get; set; }

    public DateTimeOffset? LastReadAt { get; set; }

    public decimal? LastCoinIn { get; set; }

    public decimal? LastCoinOut { get; set; }

    public decimal? LastJackpot { get; set; }

    public long? LastGamesPlayed { get; set; }

    public decimal? LastCashDrop { get; set; }

    public uint Version { get; set; }
}

internal sealed class MeterReadingRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid MachineId { get; set; }

    public DateTimeOffset ReadAt { get; set; }

    public decimal CoinIn { get; set; }

    public decimal CoinOut { get; set; }

    public decimal Jackpot { get; set; }

    public long GamesPlayed { get; set; }

    public decimal CashDrop { get; set; }

    public decimal DeltaCoinIn { get; set; }

    public decimal DeltaCoinOut { get; set; }

    public decimal DeltaJackpot { get; set; }

    public long DeltaGamesPlayed { get; set; }

    public decimal DeltaCashDrop { get; set; }

    public string Method { get; set; } = string.Empty;

    public string Reference { get; set; } = string.Empty;

    public bool IsReset { get; set; }

    public string? Note { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

internal sealed class MeterAdjustmentRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid MachineId { get; set; }

    public DateOnly BusinessDate { get; set; }

    public decimal DeltaCoinIn { get; set; }

    public decimal DeltaCoinOut { get; set; }

    public decimal DeltaJackpot { get; set; }

    public long DeltaGamesPlayed { get; set; }

    public decimal DeltaCashDrop { get; set; }

    public string Note { get; set; } = string.Empty;

    public string Reference { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

internal sealed class IncidentRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid MachineId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Reference { get; set; } = string.Empty;

    public DateTimeOffset OpenedAt { get; set; }

    public Guid OpenedActorId { get; set; }

    public string OpenedTerminal { get; set; } = string.Empty;

    public string OpenedReasonCode { get; set; } = string.Empty;

    public Guid OpenedCorrelationId { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public string? Resolution { get; set; }

    public Guid? ClosedActorId { get; set; }

    public string? ClosedTerminal { get; set; }

    public string? ClosedReasonCode { get; set; }

    public Guid? ClosedCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class AlertRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid MachineId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Detail { get; set; } = string.Empty;

    public DateTimeOffset RaisedAt { get; set; }

    public DateTimeOffset? AcknowledgedAt { get; set; }

    public Guid? AcknowledgedBy { get; set; }

    public uint Version { get; set; }
}

internal sealed class StateCorrectionRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid MachineId { get; set; }

    public DateTimeOffset NewLastReadAt { get; set; }

    public decimal CoinIn { get; set; }

    public decimal CoinOut { get; set; }

    public decimal Jackpot { get; set; }

    public long GamesPlayed { get; set; }

    public decimal CashDrop { get; set; }

    public bool SupersedesReadings { get; set; }

    public DateTimeOffset? PrevLastReadAt { get; set; }

    public decimal? PrevCoinIn { get; set; }

    public decimal? PrevCoinOut { get; set; }

    public decimal? PrevJackpot { get; set; }

    public long? PrevGamesPlayed { get; set; }

    public decimal? PrevCashDrop { get; set; }

    public long MachineVersion { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public string Note { get; set; } = string.Empty;

    public string Reference { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; set; }

    public Guid RequestedBy { get; set; }

    public string RequestedTerminal { get; set; } = string.Empty;

    public string RequestedReasonCode { get; set; } = string.Empty;

    public Guid RequestedCorrelationId { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public Guid? DecidedBy { get; set; }

    public string? DecidedTerminal { get; set; }

    public string? DecidedReasonCode { get; set; }

    public Guid? DecidedCorrelationId { get; set; }

    public uint Version { get; set; }
}
