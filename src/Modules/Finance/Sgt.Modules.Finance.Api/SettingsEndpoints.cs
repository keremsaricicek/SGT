using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.Settings;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>
/// Ayar değişikliği önerisi (Spec 019 KK4). RequestId idempotency anahtarıdır; Scope: Vault, PlayerAccount, Marker, Crypto, CompPayout;
/// Document: kapsamın belgesi (GET /settings/finance mevcut/varsayılan belgeleri gösterir). Note kişisel veri içermez.
/// </summary>
public sealed record SettingProposalRequest(Guid RequestId, string Scope, JsonElement Document, string? Note, string ReasonCode);

public sealed record SettingDecisionRequest(bool Approve, string ReasonCode);

/// <summary>Tesis ayarı uçları: tavan, eşik, kur sapması, discount tavanı. Öner ve onayla ayrı izinlerdir; değişiklik dört gözlüdür.</summary>
public static class SettingsEndpoints
{
    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/settings/finance").RequireAuthorization(SgtClaims.Policy).WithTags("FinanceSettings");

        api.MapGet("/", async (IRequestContext request, IQueryHandler<GetFacilitySettingsQuery, FacilitySettings> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetFacilitySettingsQuery(request.TenantId), ct)))
            .RequirePermission("settings.finance:view")
            .Produces<FacilitySettings>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/proposals", async (string? scope, string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListSettingProposalsQuery, SettingProposalPage> handler, CancellationToken ct) =>
            Parse(scope, out FacilityPolicyScope? s) && Parse(status, out DecisionStatus? st)
                ? Results.Ok(await handler.Handle(new ListSettingProposalsQuery(request.TenantId, s, st, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz kapsam veya durum filtresi."))
            .RequirePermission("settings.finance:view")
            .Produces<SettingProposalPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/proposals", async (SettingProposalRequest body, IRequestContext request, ICommandHandler<ProposeSettingCommand, Guid> handler, CancellationToken ct) =>
            !Enum.TryParse<FacilityPolicyScope>(body.Scope, true, out var scope) || !Enum.IsDefined(scope)
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz ayar kapsamı.")
                : await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                    (await handler.Handle(new ProposeSettingCommand(request.TenantId, body.RequestId, scope, body.Document.GetRawText(), body.Note, audit), ct))
                    .ToHttp(id => Results.Created("/api/v1/settings/finance/proposals", new CreatedId(id)))))
            .RequirePermission("settings.finance:propose")
            .ProducesCreatedCommand();

        api.MapPost("/proposals/{proposalId:guid}/decision", async (Guid proposalId, SettingDecisionRequest body, IRequestContext request, ICommandHandler<DecideSettingCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideSettingCommand(request.TenantId, proposalId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("settings.finance:approve")
            .ProducesNoContentCommand();

        return app;
    }

    private static bool Parse<TEnum>(string? value, out TEnum? parsed)
        where TEnum : struct, Enum
    {
        parsed = null;
        if (value is null)
        {
            return true;
        }

        if (!Enum.TryParse<TEnum>(value, true, out var e) || !Enum.IsDefined(e))
        {
            return false;
        }

        parsed = e;
        return true;
    }
}
