using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Contracts;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Application;

public enum ToolOutcome
{
    Succeeded,
    Denied,
    Rejected,
    Failed,
}

public sealed record ToolRunResult(ToolOutcome Outcome, string Text);

/// <summary>
/// Tek bir araç çağrısını güvenle yürütür (Spec 048 KK3-KK5, KK8): beyaz liste, KONUŞAN KULLANICININ yetkisi, tenant kapsamı,
/// günlük ve denetim. Model veya araç çıktısı yetkiyi genişletemez; yetki her çağrıda kullanıcının kendi kimliğiyle sorulur.
/// </summary>
public sealed class ToolRunner(ToolRegistry registry, IPermissionChecker permissions, IToolCallLog log, IAssistantOutbox outbox, IClock clock)
{
    public const string NotSupportedText = "Bu işlem asistanda desteklenmiyor.";
    public const string DeniedText = "Bu bilgi için yetkiniz yok.";

    public async Task<ToolRunResult> Run(TenantId tenantId, Guid sessionId, AuditContext audit, string toolName, IReadOnlyDictionary<string, string> arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(arguments);
        var tool = registry.Find(toolName);
        if (tool is null)
        {
            Record(tenantId, sessionId, audit, Sanitize(toolName), ToolOutcome.Rejected, arguments);
            return new ToolRunResult(ToolOutcome.Rejected, NotSupportedText);
        }

        if (!await permissions.HasPermission(tenantId, audit.Actor, tool.RequiredPermission, ct))
        {
            Record(tenantId, sessionId, audit, tool.Name, ToolOutcome.Denied, arguments);
            return new ToolRunResult(ToolOutcome.Denied, DeniedText);
        }

        var result = await tool.Run(new ToolContext(tenantId, audit.Actor), arguments, ct);
        Record(tenantId, sessionId, audit, tool.Name, result.IsSuccess ? ToolOutcome.Succeeded : ToolOutcome.Failed, arguments);
        return result.IsSuccess ? new ToolRunResult(ToolOutcome.Succeeded, result.Value) : new ToolRunResult(ToolOutcome.Failed, result.Error.Message);
    }

    /// <summary>Model çıktısından gelen ad günlüğe ve olaya yazılmadan önce kısaltılır ve temizlenir.</summary>
    private static string Sanitize(string? name)
    {
        var clean = new string((name ?? string.Empty).Where(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-').Take(40).ToArray());
        return clean.Length == 0 ? "unknown" : clean;
    }

    private void Record(TenantId tenantId, Guid sessionId, AuditContext audit, string tool, ToolOutcome outcome, IReadOnlyDictionary<string, string> arguments)
    {
        var at = clock.UtcNow;
        log.Add(new ToolCallRecord(Guid.NewGuid(), tenantId, sessionId, audit, tool, outcome.ToString(), Digest(arguments), at));
        outbox.Add(new AssistantToolCalledV1(Guid.NewGuid(), audit.CorrelationId, at, tenantId, audit, tool, outcome.ToString()));
    }

    /// <summary>Argümanların özeti; değerler günlüğe yazılmaz (kişisel veri olabilir).</summary>
    internal static string Digest(IReadOnlyDictionary<string, string> arguments)
    {
        var canonical = string.Join(';', arguments.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}={a.Value}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
