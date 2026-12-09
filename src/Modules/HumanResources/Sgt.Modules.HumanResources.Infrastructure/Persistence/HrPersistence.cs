using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.HumanResources.Application.Ports;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

internal static class AuditMapping
{
    public static AuditContext ToAudit(AuditedRow r) => new(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId);

    public static void Copy(AuditContext audit, AuditedRow row)
    {
        row.ActorId = audit.Actor.Value;
        row.Terminal = audit.Terminal;
        row.ReasonCode = audit.Reason.Value;
        row.CorrelationId = audit.CorrelationId;
    }

    public static AuditContext? Decision(DecisionRow r) =>
        r.DecidedBy is { } by && r.DecisionTerminal is not null && r.DecisionReasonCode is not null && r.DecisionCorrelationId is { } c
            ? new AuditContext(new UserId(by), r.DecisionTerminal, ReasonCode.Of(r.DecisionReasonCode), c)
            : null;

    public static FourEyesDecision FourEyes(DecisionRow r) =>
        FourEyesDecision.Restore(new UserId(r.ActorId), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt);

    public static void CopyDecision(FourEyesDecision decision, AuditContext? audit, DecisionRow row)
    {
        row.Status = decision.Status.ToString();
        row.DecidedBy = decision.DecidedBy?.Value;
        row.DecidedAt = decision.DecidedAt;
        row.DecisionTerminal = audit?.Terminal;
        row.DecisionReasonCode = audit?.Reason.Value;
        row.DecisionCorrelationId = audit?.CorrelationId;
    }
}

internal sealed class HrOutbox(HrDbContext db, IntegrationEventSerializer serializer) : IHrOutbox
{
    public void Add(IIntegrationEvent integrationEvent) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(integrationEvent));
}

/// <summary>
/// Tek SaveChanges (kendi transaction'ı): kayıtlar + denetim olayları birlikte yazılır. Eşzamanlı değişiklik (xmin) veya aynı kimlik/anahtarla yarışan
/// ikinci yazım (tekillik ihlali) 409'a çevrilir; hiçbir şey yazılmaz.
/// </summary>
/// <summary>İstek kapsamında kaydedilen personel veri maskelemeleri; Commit'te SaveChanges'ten sonra aynı işlemde çalışır.</summary>
internal sealed class PendingErasures
{
    public List<(Guid TenantId, Guid EmployeeId)> Items { get; } = [];
}

internal sealed class HrUnitOfWork(HrDbContext db, PendingErasures erasures) : IHrUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        var transaction = db.Database.CurrentTransaction;
        try
        {
            if (erasures.Items.Count > 0 && transaction is null)
            {
                transaction = await db.Database.BeginTransactionAsync(ct);
            }

            await db.SaveChangesAsync(ct);
            foreach (var (tenant, employee) in erasures.Items)
            {
                await EmployeeDataEraser.Run(db, tenant, employee, ct);
            }

            erasures.Items.Clear();
            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("İK kaydı başka bir kullanıcı tarafından değiştirildi.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı kayıt aynı anda başka bir istekle yazıldı.", e);
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<HrDbContext>
{
    public HrDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<HrDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", HrDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
