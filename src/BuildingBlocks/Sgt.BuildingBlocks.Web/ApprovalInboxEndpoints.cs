using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Sgt.BuildingBlocks.Web;

/// <summary>Ortak onay kutusu satırı: <c>CanDecide</c> = çağıran kullanıcının karar izni var ve talebi kendisi açmamış (dört göz).</summary>
public sealed record ApprovalInboxItem(
    string Module, string Kind, Guid Id, string Summary, Guid RequestedBy, DateTimeOffset RequestedAt,
    string? Currency, decimal? Amount, string DecisionPath, string ApprovePermission, bool CanDecide);

public sealed record ApprovalInboxPage(IReadOnlyList<ApprovalInboxItem> Items, string? NextCursor, IReadOnlyList<string> UnavailableModules);

/// <summary>Spec 071: tüm modüllerin bekleyen dört göz taleplerini tek listede toplar; karar her modülün kendi ucuna verilir.</summary>
public static class ApprovalInboxEndpoints
{
    private const int MaxPage = 100;

    public static IEndpointRouteBuilder MapApprovalInboxEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/approvals/pending", async (string? cursor, int? limit, string? module, IRequestContext request,
                IEnumerable<IPendingApprovalSource> sources, IPermissionChecker permissions, ILoggerFactory logs, CancellationToken ct) =>
            {
                var take = Math.Clamp(limit ?? 50, 1, MaxPage);
                if (!TryParseCursor(cursor, out var after))
                {
                    return ResultHttpExtensions.Problem(new Error("Approvals.InvalidCursor", "Sayfa imleci geçersiz.", ErrorKind.Validation));
                }

                var log = logs.CreateLogger("Sgt.ApprovalInbox");
                var cache = new Dictionary<string, bool>();
                var items = new List<ApprovalInboxItem>();
                var unavailable = new List<string>();
                var more = false;
                foreach (var source in sources.Where(s => module is null || string.Equals(s.Module, module, StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        // İzni olmayan türler listeden düşebilir; yeterince dolana dek sayfa sayfa çekilir (en çok 5 tur).
                        var cur = after;
                        for (var round = 0; round < 5; round++)
                        {
                            var page = await source.List(request.TenantId, cur, take + 1, ct);
                            foreach (var p in page)
                            {
                                if (!cache.TryGetValue(p.ApprovePermission, out var allowed))
                                {
                                    allowed = cache[p.ApprovePermission] = await permissions.HasPermission(request.TenantId, request.UserId, p.ApprovePermission, ct);
                                }

                                if (allowed)
                                {
                                    items.Add(new ApprovalInboxItem(p.Module, p.Kind, p.Id, p.Summary, p.RequestedBy, p.RequestedAt, p.Currency, p.Amount, p.DecisionPath, p.ApprovePermission, p.RequestedBy != request.UserId.Value));
                                }
                            }

                            if (page.Count <= take || items.Count > take)
                            {
                                break;
                            }

                            cur = new PendingApprovalCursor(page[^1].RequestedAt, page[^1].Id);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Bir modülün hatası diğerlerini düşürmez; istemci eksik modülü görür.
                        SourceFailed(log, ex, source.Module);
                        unavailable.Add(source.Module);
                    }
                }

                var ordered = items.OrderBy(i => i.RequestedAt).ThenBy(i => i.Id).ToList();
                more = ordered.Count > take;
                var result = ordered.Take(take).ToList();
                var next = more ? Encode(result[^1]) : null;
                return Results.Ok(new ApprovalInboxPage(result, next, unavailable));
            })
            .RequirePermission("approvals.inbox:view")
            .WithTags("Approvals");
        return app;
    }

    private static readonly Action<ILogger, string, Exception?> SourceFailedLog =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(7101, nameof(SourceFailedLog)), "Onay kutusu kaynağı okunamadı: {Module}");

    private static void SourceFailed(ILogger log, Exception ex, string module) => SourceFailedLog(log, module, ex);

    private static string Encode(ApprovalInboxItem i) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(i.RequestedAt.UtcTicks.ToString(CultureInfo.InvariantCulture) + "|" + i.Id));

    private static bool TryParseCursor(string? cursor, out PendingApprovalCursor? result)
    {
        result = null;
        if (string.IsNullOrEmpty(cursor))
        {
            return true;
        }

        try
        {
            var parts = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|');
            if (parts.Length == 2 && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id))
            {
                result = new PendingApprovalCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
                return true;
            }
        }
        catch (FormatException)
        {
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        return false;
    }
}
