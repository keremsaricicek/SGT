using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence;

/// <summary>GamingFloor şeması. rating_corrections append-only'dir (Spec 007 KK6).</summary>
public sealed partial class FloorDbContext(DbContextOptions<FloorDbContext> options) : DbContext(options)
{
    public const string Schema = "gaming_floor";

    internal DbSet<TableRow> Tables => Set<TableRow>();

    internal DbSet<RatingRow> Ratings => Set<RatingRow>();

    internal DbSet<TerminalRow> Terminals => Set<TerminalRow>();

    internal DbSet<ChipEntryRow> ChipEntries => Set<ChipEntryRow>();

    internal DbSet<SlotMachineRow> SlotMachines => Set<SlotMachineRow>();

    internal DbSet<MeterReadingRow> MeterReadings => Set<MeterReadingRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();
        ConfigureDealers(modelBuilder);

        modelBuilder.Entity<TableRow>(e =>
        {
            e.ToTable("gaming_tables");
            e.HasKey(t => t.Id);
            e.HasIndex(t => new { t.TenantId, t.Code }).IsUnique();
            e.Property(t => t.Code).HasMaxLength(20);
            e.Property(t => t.GameType).HasMaxLength(20);
            e.Property(t => t.Currency).HasMaxLength(3);
            e.Property(t => t.MinBet).HasPrecision(18, 2);
            e.Property(t => t.MaxBet).HasPrecision(18, 2);
            e.Property(t => t.HouseEdgePercent).HasPrecision(5, 2);
            e.Property(t => t.Version).IsRowVersion();
            e.HasMany(t => t.Sessions).WithOne().HasForeignKey(s => s.TableId);
        });

        modelBuilder.Entity<TableSessionRow>(e =>
        {
            e.ToTable("table_sessions");
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedNever();
            e.HasIndex(s => s.TableId).IsUnique().HasFilter("closed_at IS NULL");
            e.Property(s => s.OpeningStock).HasPrecision(18, 2);
            e.Property(s => s.ClosingStock).HasPrecision(18, 2);
        });

        modelBuilder.Entity<RatingRow>(e =>
        {
            e.ToTable("ratings");
            e.HasKey(r => r.Id);
            e.HasIndex(r => new { r.TenantId, r.PlayerId }).IsUnique().HasFilter("finished_at IS NULL");
            e.HasIndex(r => new { r.TenantId, r.TableId }).HasFilter("finished_at IS NULL");
            e.Property(r => r.TableCode).HasMaxLength(20);
            e.Property(r => r.Currency).HasMaxLength(3);
            e.Property(r => r.HouseEdgePercent).HasPrecision(5, 2);
            e.Property(r => r.AverageBet).HasPrecision(18, 2);
            e.Property(r => r.PlayerResult).HasPrecision(18, 2);
            e.Property(r => r.TheoreticalWin).HasPrecision(18, 2);
            e.Property(r => r.OpeningChips).HasPrecision(18, 2);
            e.Property(r => r.ChipsInFront).HasPrecision(18, 2);
            e.Property(r => r.TotalBet).HasPrecision(18, 2);
            e.Property(r => r.HandResult).HasPrecision(18, 2);
            e.HasIndex(r => new { r.TableId, r.Seat }).IsUnique().HasFilter("finished_at IS NULL AND seat IS NOT NULL");
            e.HasIndex(r => new { r.TenantId, r.FinishedAt }).HasFilter("finished_at IS NOT NULL").HasDatabaseName("ix_ratings_tenant_finished_at"); // günlük/aralık raporları
            e.HasIndex(r => new { r.TenantId, r.TableId, r.StartedAt }); // masa oturumundan beri el sonucu toplamı (HandResultSince)
            e.Property(r => r.Version).IsRowVersion();
            e.HasMany(r => r.Corrections).WithOne().HasForeignKey(c => c.RatingId);
        });

        modelBuilder.Entity<TerminalRow>(e =>
        {
            e.ToTable("casino_terminals");
            e.HasKey(t => t.Id);
            e.Property(t => t.Id).ValueGeneratedNever();
            e.HasIndex(t => new { t.TenantId, t.Code }).IsUnique();
            e.Property(t => t.Code).HasMaxLength(100);
            e.Property(t => t.Kind).HasMaxLength(20);
            e.Property(t => t.KeyHash).HasMaxLength(64);
            e.Property(t => t.Version).IsRowVersion();
        });

        // Chip girişleri append-only (Spec 027); anahtar istemci RequestId'sidir (idempotency).
        modelBuilder.Entity<ChipEntryRow>(e =>
        {
            e.ToTable("chip_entries");
            e.HasKey(c => new { c.TenantId, c.RequestId });
            e.HasIndex(c => c.RatingId);
            e.HasIndex(c => new { c.TenantId, c.At }); // günlük/aralık okuması
            e.Property(c => c.Kind).HasMaxLength(20);
            e.Property(c => c.Currency).HasColumnType("character(3)"); // rating'in para birimi (bu satırı okuyan para birimini rating'e bağlamadan görsün)
            e.Property(c => c.Bet).HasPrecision(18, 2);
            e.Property(c => c.ChipDelta).HasPrecision(18, 2);
            e.Property(c => c.ChipsAfter).HasPrecision(18, 2);
            e.Property(c => c.TotalBetAfter).HasPrecision(18, 2);
            e.Property(c => c.Terminal).HasMaxLength(100);
            e.Property(c => c.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<SlotMachineRow>(e =>
        {
            e.ToTable("slot_machines");
            e.HasKey(m => m.Id);
            e.HasIndex(m => new { m.TenantId, m.AssetNumber }).IsUnique();
            e.Property(m => m.AssetNumber).HasMaxLength(30);
            e.Property(m => m.Area).HasMaxLength(100);
            e.Property(m => m.Manufacturer).HasMaxLength(100);
            e.Property(m => m.Model).HasMaxLength(100);
            e.Property(m => m.Currency).HasMaxLength(3);
            e.Property(m => m.Denomination).HasPrecision(18, 4);
            e.Property(m => m.LastCoinIn).HasPrecision(18, 2);
            e.Property(m => m.LastCoinOut).HasPrecision(18, 2);
            e.Property(m => m.LastJackpot).HasPrecision(18, 2);
            e.Property(m => m.Version).IsRowVersion();
        });

        modelBuilder.Entity<MeterReadingRow>(e =>
        {
            e.ToTable("meter_readings");
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasIndex(r => new { r.TenantId, r.Source, r.SourceReference }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.ReadAt });
            e.HasIndex(r => new { r.MachineId, r.ReadAt });
            e.Property(r => r.Source).HasMaxLength(10);
            e.Property(r => r.SourceReference).HasMaxLength(200);
            e.Property(r => r.Note).HasMaxLength(500);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.CoinIn).HasPrecision(18, 2);
            e.Property(r => r.CoinOut).HasPrecision(18, 2);
            e.Property(r => r.Jackpot).HasPrecision(18, 2);
            e.Property(r => r.DeltaCoinIn).HasPrecision(18, 2);
            e.Property(r => r.DeltaCoinOut).HasPrecision(18, 2);
            e.Property(r => r.DeltaJackpot).HasPrecision(18, 2);
        });

        modelBuilder.Entity<RatingCorrectionRow>(e =>
        {
            e.ToTable("rating_corrections");
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.PreviousAverageBet).HasPrecision(18, 2);
            e.Property(c => c.PreviousPlayerResult).HasPrecision(18, 2);
            e.Property(c => c.AverageBet).HasPrecision(18, 2);
            e.Property(c => c.PlayerResult).HasPrecision(18, 2);
            e.Property(c => c.Terminal).HasMaxLength(100);
            e.Property(c => c.ReasonCode).HasMaxLength(50);
        });
    }
}

internal sealed class TableRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string GameType { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal MinBet { get; set; }

    public decimal MaxBet { get; set; }

    public decimal HouseEdgePercent { get; set; }

    public int HandsPerHour { get; set; }

    public bool IsActive { get; set; } = true;

    public uint Version { get; set; }

    public List<TableSessionRow> Sessions { get; set; } = [];
}

internal sealed class TableSessionRow
{
    public Guid Id { get; set; }

    public Guid TableId { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public Guid OpenedBy { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public Guid? ClosedBy { get; set; }

    public decimal OpeningStock { get; set; }

    public decimal? ClosingStock { get; set; }
}

internal sealed class RatingRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid PlayerId { get; set; }

    public Guid TableId { get; set; }

    public string TableCode { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal HouseEdgePercent { get; set; }

    public int HandsPerHour { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public Guid StartedBy { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public decimal? AverageBet { get; set; }

    public decimal? PlayerResult { get; set; }

    public decimal? TheoreticalWin { get; set; }

    public int? Seat { get; set; }

    public decimal OpeningChips { get; set; }

    public decimal ChipsInFront { get; set; }

    public decimal TotalBet { get; set; }

    public int HandCount { get; set; }

    public decimal HandResult { get; set; }

    public DateTimeOffset? LastEntryAt { get; set; }

    public uint Version { get; set; }

    public List<RatingCorrectionRow> Corrections { get; set; } = [];
}

internal sealed class RatingCorrectionRow
{
    public Guid Id { get; set; }

    public Guid RatingId { get; set; }

    public decimal PreviousAverageBet { get; set; }

    public decimal? PreviousPlayerResult { get; set; }

    public decimal AverageBet { get; set; }

    public decimal? PlayerResult { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class SlotMachineRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string AssetNumber { get; set; } = string.Empty;

    public string Area { get; set; } = string.Empty;

    public string Manufacturer { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public decimal Denomination { get; set; }

    public string Currency { get; set; } = string.Empty;

    public DateTimeOffset? LastReadAt { get; set; }

    public decimal? LastCoinIn { get; set; }

    public decimal? LastCoinOut { get; set; }

    public decimal? LastJackpot { get; set; }

    public long? LastGamesPlayed { get; set; }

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

    public decimal DeltaCoinIn { get; set; }

    public decimal DeltaCoinOut { get; set; }

    public decimal DeltaJackpot { get; set; }

    public long DeltaGamesPlayed { get; set; }

    public string Source { get; set; } = string.Empty;

    public string SourceReference { get; set; } = string.Empty;

    public bool IsReset { get; set; }

    public string? Note { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

internal sealed class TerminalRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public DateTimeOffset RegisteredAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string KeyHash { get; set; } = string.Empty;

    public uint Version { get; set; }
}

internal sealed class ChipEntryRow
{
    public Guid TenantId { get; set; }

    public Guid RequestId { get; set; }

    public Guid Id { get; set; }

    public Guid RatingId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public decimal Bet { get; set; }

    public decimal ChipDelta { get; set; }

    public decimal ChipsAfter { get; set; }

    public decimal TotalBetAfter { get; set; }

    public int HandNumber { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }

    public string Currency { get; set; } = string.Empty;
}
