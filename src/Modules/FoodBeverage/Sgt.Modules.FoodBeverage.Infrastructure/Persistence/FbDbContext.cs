using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.FoodBeverage.Infrastructure.Persistence;

/// <summary>F&amp;B şeması. Adisyon kalemleri, ödemeler ve stok hareketleri append-only'dir (Spec 031 KK10, 032 KK6).</summary>
public sealed class FbDbContext(DbContextOptions<FbDbContext> options) : DbContext(options)
{
    public const string Schema = "fb";

    internal DbSet<PaymentCorrectionRow> PaymentCorrections => Set<PaymentCorrectionRow>();

    internal DbSet<OutletRow> Outlets => Set<OutletRow>();

    internal DbSet<MenuItemRow> MenuItems => Set<MenuItemRow>();

    internal DbSet<TabRow> Tabs => Set<TabRow>();

    internal DbSet<StockItemRow> StockItems => Set<StockItemRow>();

    internal DbSet<StockMovementRow> StockMovements => Set<StockMovementRow>();

    internal DbSet<RecipeLineRow> RecipeLines => Set<RecipeLineRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<OutletRow>(e =>
        {
            e.ToTable("outlets");
            e.HasKey(o => new { o.TenantId, o.Id });
            e.HasIndex(o => new { o.TenantId, o.Code }).IsUnique();
            e.Property(o => o.Code).HasMaxLength(20);
            e.Property(o => o.Name).HasMaxLength(100);
            e.Property(o => o.Kind).HasMaxLength(20);
        });

        modelBuilder.Entity<MenuItemRow>(e =>
        {
            e.ToTable("menu_items");
            e.HasKey(i => new { i.TenantId, i.Id });
            e.HasIndex(i => new { i.TenantId, i.Category, i.Name });
            e.Property(i => i.Name).HasMaxLength(100);
            e.Property(i => i.Category).HasMaxLength(50);
            e.Property(i => i.Currency).HasColumnType("char(3)");
            e.Property(i => i.Price).HasPrecision(18, 2);
            e.Property(i => i.TaxRatePercent).HasPrecision(5, 2);
            e.Property(i => i.Version).IsRowVersion();
        });

        modelBuilder.Entity<TabRow>(e =>
        {
            e.ToTable("tabs");
            e.HasKey(t => new { t.TenantId, t.Id });
            e.HasIndex(t => new { t.TenantId, t.OpenedAt, t.Id });
            e.HasIndex(t => new { t.TenantId, t.Status, t.OpenedAt });
            e.HasIndex(t => new { t.TenantId, t.ClosedAt }).HasFilter("status = 'Closed'").HasDatabaseName("ix_tabs_tenant_closed_at"); // rapor: kapanan adisyonlar
            e.Property(t => t.Place).HasMaxLength(50);
            e.Property(t => t.Currency).HasColumnType("char(3)");
            e.Property(t => t.Status).HasMaxLength(10);
            e.Property(t => t.Version).IsRowVersion();
            e.HasMany(t => t.Lines).WithOne().HasForeignKey(l => new { l.TenantId, l.TabId });
            e.HasMany(t => t.VoidRequests).WithOne().HasForeignKey(v => new { v.TenantId, v.TabId });
            e.HasMany(t => t.Payments).WithOne().HasForeignKey(p => new { p.TenantId, p.TabId });
        });

        modelBuilder.Entity<TabLineRow>(e =>
        {
            e.ToTable("tab_lines");
            e.HasKey(l => new { l.TenantId, l.Id });
            e.Property(l => l.Terminal).HasMaxLength(100);
            e.Property(l => l.ReasonCode).HasMaxLength(50);
            e.HasIndex(l => new { l.TenantId, l.ReversesLineId }).IsUnique().HasFilter("reverses_line_id IS NOT NULL").HasDatabaseName("ux_tab_lines_one_reversal");
            e.Property(l => l.Name).HasMaxLength(100);
            e.Property(l => l.UnitPrice).HasPrecision(18, 2);
            e.Property(l => l.TaxRatePercent).HasPrecision(5, 2);
        });

        modelBuilder.Entity<VoidRequestRow>(e =>
        {
            e.ToTable("void_requests");
            e.HasKey(v => new { v.TenantId, v.Id });
            e.Property(v => v.Note).HasMaxLength(500);
            e.Property(v => v.Status).HasMaxLength(10);
            e.Property(v => v.RequestTerminal).HasMaxLength(100);
            e.Property(v => v.RequestReasonCode).HasMaxLength(50);
            e.Property(v => v.DecisionTerminal).HasMaxLength(100);
            e.Property(v => v.DecisionReasonCode).HasMaxLength(50);
        });

        // Kapalı adisyon ödeme düzeltmesi (Spec 053): adisyon satırına dokunmaz (kapalı adisyon değişmez); ödeme başına tek bekleyen/onaylı düzeltme.
        modelBuilder.Entity<PaymentCorrectionRow>(e =>
        {
            e.ToTable("payment_corrections");
            e.HasKey(c => new { c.TenantId, c.Id });
            e.HasIndex(c => new { c.TenantId, c.TabId });
            e.HasIndex(c => new { c.TenantId, c.PaymentId }).IsUnique().HasFilter("status IN ('Pending','Approved')").HasDatabaseName("ux_payment_corrections_one_active");
            e.Property(c => c.Method).HasMaxLength(12);
            e.Property(c => c.Currency).HasColumnType("char(3)");
            e.Property(c => c.Amount).HasPrecision(18, 2);
            e.Property(c => c.Note).HasMaxLength(500);
            e.Property(c => c.Status).HasMaxLength(10);
            e.Property(c => c.RequestTerminal).HasMaxLength(100);
            e.Property(c => c.RequestReasonCode).HasMaxLength(50);
            e.Property(c => c.DecisionTerminal).HasMaxLength(100);
            e.Property(c => c.DecisionReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<TabPaymentRow>(e =>
        {
            e.ToTable("tab_payments");
            e.HasKey(p => new { p.TenantId, p.Id });
            e.HasIndex(p => new { p.TenantId, p.PlayerId }).HasFilter("player_id IS NOT NULL");
            e.Property(p => p.Method).HasMaxLength(12);
            e.Property(p => p.Currency).HasColumnType("char(3)");
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.Property(p => p.RoomReference).HasMaxLength(50);
        });

        modelBuilder.Entity<StockItemRow>(e =>
        {
            e.ToTable("stock_items");
            e.HasKey(i => new { i.TenantId, i.Id });
            e.Property(i => i.Name).HasMaxLength(100);
            e.Property(i => i.Unit).HasMaxLength(10);
            e.Property(i => i.Balance).HasPrecision(18, 3);
            e.Property(i => i.Version).IsRowVersion();
            e.HasMany(i => i.Movements).WithOne().HasForeignKey(m => new { m.TenantId, m.StockItemId });
        });

        modelBuilder.Entity<StockMovementRow>(e =>
        {
            e.ToTable("stock_movements");
            e.HasKey(m => new { m.TenantId, m.Id });
            e.HasIndex(m => new { m.TenantId, m.StockItemId, m.At, m.Id });
            e.HasIndex(m => new { m.TenantId, m.At }).HasDatabaseName("ix_stock_movements_tenant_at"); // rapor: dönem sonu stok
            e.HasIndex(m => new { m.TenantId, m.SourceId, m.StockItemId }).IsUnique().HasFilter("kind = 'Sale'").HasDatabaseName("ux_stock_movements_sale_once");
            e.Property(m => m.Kind).HasMaxLength(20);
            e.Property(m => m.Quantity).HasPrecision(18, 3);
            e.Property(m => m.Note).HasMaxLength(500);
            e.Property(m => m.Terminal).HasMaxLength(100);
            e.Property(m => m.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<RecipeLineRow>(e =>
        {
            e.ToTable("recipe_lines");
            e.HasKey(r => new { r.TenantId, r.MenuItemId, r.Version, r.StockItemId });
            e.HasOne<MenuItemRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.MenuItemId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StockItemRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.StockItemId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Quantity).HasPrecision(18, 3);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });
    }
}

internal sealed class OutletRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;
}

internal sealed class MenuItemRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Price { get; set; }

    public decimal TaxRatePercent { get; set; }

    public bool IsActive { get; set; }

    public uint Version { get; set; }
}

internal sealed class TabRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid OutletId { get; set; }

    public string Place { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public Guid? PlayerId { get; set; }

    public Guid OpenedBy { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset? ClosedAt { get; set; }

    public Guid? ClosedBy { get; set; }

    /// <summary>Her değişiklik bu sayıyı artırır; eşzamanlı işlemler xmin ile çakışır.</summary>
    public int Touch { get; set; }

    public uint Version { get; set; }

    public List<TabLineRow> Lines { get; set; } = [];

    public List<VoidRequestRow> VoidRequests { get; set; } = [];

    public List<TabPaymentRow> Payments { get; set; } = [];
}

internal sealed class TabLineRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid TabId { get; set; }

    public Guid MenuItemId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal TaxRatePercent { get; set; }

    public Guid? ReversesLineId { get; set; }

    public Guid AddedBy { get; set; }

    public DateTimeOffset At { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

internal sealed class PaymentCorrectionRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid TabId { get; set; }

    public Guid PaymentId { get; set; }

    public string Method { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public Guid? PlayerId { get; set; }

    /// <summary>Serbest metin: kişisel/sağlık verisi yazılmaz.</summary>
    public string Note { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string RequestTerminal { get; set; } = string.Empty;

    public string RequestReasonCode { get; set; } = string.Empty;

    public Guid RequestCorrelationId { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }
}

internal sealed class VoidRequestRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid TabId { get; set; }

    public Guid LineId { get; set; }

    /// <summary>Serbest metin: kişisel/sağlık verisi yazılmaz.</summary>
    public string Note { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string RequestTerminal { get; set; } = string.Empty;

    public string RequestReasonCode { get; set; } = string.Empty;

    public Guid RequestCorrelationId { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }
}

internal sealed class TabPaymentRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid TabId { get; set; }

    public string Method { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public Guid? PlayerId { get; set; }

    public string? RoomReference { get; set; }
}

internal sealed class StockItemRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    /// <summary>Hareket toplamının önbelleği; aynı işlemde güncellenir, tetikleyici toplamla eşitliği doğrular.</summary>
    public decimal Balance { get; set; }

    public int MovementCount { get; set; }

    public uint Version { get; set; }

    public List<StockMovementRow> Movements { get; set; } = [];
}

internal sealed class StockMovementRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid StockItemId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    public Guid SourceId { get; set; }

    public string Note { get; set; } = string.Empty;

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class RecipeLineRow
{
    public Guid TenantId { get; set; }

    public Guid MenuItemId { get; set; }

    /// <summary>Reçete sürümü (1'den başlar); güncel olan en yüksek sürümdür, eskiler değişmez.</summary>
    public int Version { get; set; }

    public Guid StockItemId { get; set; }

    public decimal Quantity { get; set; }

    public Guid DefinedBy { get; set; }

    public DateTimeOffset DefinedAt { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}
