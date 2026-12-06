using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

/// <summary>
/// İK şeması (Spec 037-040). Değer ve denetim kayıtları append-only; karar tabloları yalnız Pending'den çıkışa açıktır (tetikleyiciler migration'da).
/// Serbest metin alanlarına (etiket, gerekçe, yorum, açıklama) kişisel/sağlık verisi yazılmaz.
/// </summary>
public sealed partial class HrDbContext(DbContextOptions<HrDbContext> options) : DbContext(options)
{
    public const string Schema = "hr";

    internal DbSet<EmployeeRow> Employees => Set<EmployeeRow>();

    internal DbSet<EmployeeAnonymizationRow> EmployeeAnonymizations => Set<EmployeeAnonymizationRow>();

    internal DbSet<ContractRow> Contracts => Set<ContractRow>();

    internal DbSet<EmployeeDocumentRow> Documents => Set<EmployeeDocumentRow>();

    internal DbSet<CredentialRow> Credentials => Set<CredentialRow>();

    internal DbSet<CredentialWarningRow> CredentialWarnings => Set<CredentialWarningRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();
        ConfigureStaff(modelBuilder);
        ConfigureWorkforce(modelBuilder);
        ConfigurePayroll(modelBuilder);
        ConfigureCasino(modelBuilder);
    }
}

internal abstract class AuditedRow
{
    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

/// <summary>İsteyen denetim alanları + dört göz karar alanları (karar tabloları).</summary>
internal abstract class DecisionRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public uint Version { get; set; }
}
