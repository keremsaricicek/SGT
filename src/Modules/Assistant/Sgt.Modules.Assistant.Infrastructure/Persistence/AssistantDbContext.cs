using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Assistant.Infrastructure.Persistence;

/// <summary>
/// Assistant şeması: oturum geçmişi (şifreli, kişisel veri), araç çağrı günlüğü (append-only), işlem önerileri, konaklama talepleri, PR iş listesi.
/// Başka modülün tablosuna erişilmez; diğer modül verisi yalnız Contracts sorgularıyla okunur.
/// </summary>
public sealed class AssistantDbContext(DbContextOptions<AssistantDbContext> options) : DbContext(options)
{
    public const string Schema = "assistant";

    internal DbSet<SessionRow> Sessions => Set<SessionRow>();

    internal DbSet<MessageRow> Messages => Set<MessageRow>();

    internal DbSet<ToolCallRow> ToolCalls => Set<ToolCallRow>();

    internal DbSet<ProposalRow> Proposals => Set<ProposalRow>();

    internal DbSet<StayRequestRow> StayRequests => Set<StayRequestRow>();

    internal DbSet<WorkItemRow> WorkItems => Set<WorkItemRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<SessionRow>(e =>
        {
            e.ToTable("sessions");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.UserId, x.LastActivityAt });
            e.HasIndex(x => new { x.TenantId, x.LastActivityAt });
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<MessageRow>(e =>
        {
            e.ToTable("session_messages");
            e.HasKey(x => new { x.TenantId, x.SessionId, x.Seq });
            e.Property(x => x.Role).HasMaxLength(20);
            e.HasOne<SessionRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.SessionId }).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ToolCallRow>(e =>
        {
            e.ToTable("tool_calls");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.At });
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
            e.Property(x => x.Tool).HasMaxLength(40);
            e.Property(x => x.Outcome).HasMaxLength(20);
            e.Property(x => x.ArgumentsDigest).HasMaxLength(64);
        });

        modelBuilder.Entity<ProposalRow>(e =>
        {
            e.ToTable("action_proposals");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
            e.Property(x => x.Kind).HasMaxLength(50);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.FailureCode).HasMaxLength(100);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<StayRequestRow>(e =>
        {
            e.ToTable("stay_requests");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.RequestedAt, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Status, x.RequestedAt });
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.RequestTerminal).HasMaxLength(100);
            e.Property(x => x.RequestReasonCode).HasMaxLength(50);
            e.Property(x => x.DecisionTerminal).HasMaxLength(100);
            e.Property(x => x.DecisionReasonCode).HasMaxLength(50);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<WorkItemRow>(e =>
        {
            e.ToTable("work_items");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.CreatedAt, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Status, x.CreatedAt });
            e.HasIndex(x => new { x.TenantId, x.Kind, x.SourceId }).IsUnique();
            e.Property(x => x.Kind).HasMaxLength(30);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Version).IsRowVersion();
        });
    }
}

internal sealed class SessionRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset LastActivityAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class MessageRow
{
    public Guid TenantId { get; set; }

    public Guid SessionId { get; set; }

    public int Seq { get; set; }

    public string Role { get; set; } = string.Empty;

    /// <summary>İçerik AES-GCM ile şifreli (kişisel veri; ADR-0005).</summary>
    public string ContentEncrypted { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }
}

internal sealed class ToolCallRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid? SessionId { get; set; }

    public Guid UserId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public string Tool { get; set; } = string.Empty;

    public string Outcome { get; set; } = string.Empty;

    public string ArgumentsDigest { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    /// <summary>Saklama süresi dolunca özet maskelenir (Spec 054); satır kalır.</summary>
    public DateTimeOffset? ArgumentsMaskedAt { get; set; }
}

internal sealed class ProposalRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    public string Kind { get; set; } = string.Empty;

    /// <summary>Parametreler (JSON) şifreli: serbest not kişisel veri içerebilir.</summary>
    public string ParametersEncrypted { get; set; } = string.Empty;

    public Guid Proposer { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset? ResolvedAt { get; set; }

    public string? FailureCode { get; set; }

    public uint Version { get; set; }
}

internal sealed class StayRequestRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid PlayerId { get; set; }

    public DateOnly CheckIn { get; set; }

    public DateOnly CheckOut { get; set; }

    public int Guests { get; set; }

    public string Note { get; set; } = string.Empty;

    public bool ViaAssistant { get; set; }

    public Guid RequestedBy { get; set; }

    public string RequestTerminal { get; set; } = string.Empty;

    public string RequestReasonCode { get; set; } = string.Empty;

    public Guid RequestCorrelationId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    /// <summary>Karar verilmiş talebin notu saklama süresi dolunca maskelenir (Spec 054); satır kalır.</summary>
    public DateTimeOffset? NoteMaskedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class WorkItemRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Kind { get; set; } = string.Empty;

    public Guid SourceId { get; set; }

    public Guid PlayerId { get; set; }

    public DateOnly CheckIn { get; set; }

    public DateOnly CheckOut { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? CompletedBy { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public uint Version { get; set; }
}
