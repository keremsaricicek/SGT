using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Configuration.Application.CodeLists;
using Sgt.Modules.Configuration.Application.ExchangeRates;
using Sgt.Modules.Configuration.Contracts;

namespace Sgt.Modules.Configuration.Api;

public sealed record SetExchangeRateRequest(string Currency, decimal Buy, decimal Sell, string ReasonCode);

/// <summary>Kod (ör. CASH_SHORT) ve adlar. Adlara kişisel/sağlık verisi yazılmaz. Kod sonradan değişmez.</summary>
public sealed record DefineCodeEntryRequest(string Code, string NameTr, string NameEn, int SortOrder, string ReasonCode);

public sealed record EditCodeEntryRequest(string NameTr, string NameEn, int SortOrder, string ReasonCode);

public sealed record CodeEntryActiveRequest(string ReasonCode);

public static class ConfigurationEndpoints
{
    public static IEndpointRouteBuilder MapConfigurationEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/configuration").RequireAuthorization(SgtClaims.Policy).WithTags("Configuration");

        api.MapGet("/exchange-rates/current", async (IRequestContext request, IQueryHandler<GetCurrentRatesQuery, IReadOnlyList<ExchangeRateDto>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetCurrentRatesQuery(request.TenantId), ct)))
            .Produces<IReadOnlyList<ExchangeRateDto>>(StatusCodes.Status200OK);

        api.MapPost("/exchange-rates", async (SetExchangeRateRequest body, IRequestContext request, ICommandHandler<SetExchangeRateCommand> handler, CancellationToken ct) =>
        {
            var reason = ReasonCode.Create(body.ReasonCode);
            if (reason.IsFailure)
            {
                return ResultHttpExtensions.Problem(reason.Error);
            }

            var result = await handler.Handle(
                new SetExchangeRateCommand(request.TenantId, body.Currency, body.Buy, body.Sell, request.Audit(reason.Value)), ct);
            return result.ToHttp();
        }).RequirePermission("admin.settings:exchange_rate")
            .ProducesNoContentCommand();

        MapCodeLists(api);
        return app;
    }

    private static void MapCodeLists(RouteGroupBuilder api)
    {
        var lists = api.MapGroup("/code-lists");

        lists.MapGet("/", () => Results.Ok(Domain.CodeListKinds.All))
            .RequirePermission("admin.code_lists:view")
            .Produces<IReadOnlyList<string>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        lists.MapGet("/{list}", async (string list, bool? includeInactive, IRequestContext request, IQueryHandler<ListCodeEntriesQuery, Result<IReadOnlyList<CodeListEntryDto>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListCodeEntriesQuery(request.TenantId, list, includeInactive ?? false), ct)).ToHttp(Results.Ok))
            .RequirePermission("admin.code_lists:view")
            .Produces<IReadOnlyList<CodeListEntryDto>>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        lists.MapPost("/{list}/entries", async (string list, DefineCodeEntryRequest body, IRequestContext request, ICommandHandler<DefineCodeEntryCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefineCodeEntryCommand(request.TenantId, list, body.Code, body.NameTr, body.NameEn, body.SortOrder, audit), ct)).ToHttp()))
            .RequirePermission("admin.code_lists:define")
            .ProducesNoContentCommand();

        lists.MapPut("/{list}/entries/{code}", async (string list, string code, EditCodeEntryRequest body, IRequestContext request, ICommandHandler<EditCodeEntryCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new EditCodeEntryCommand(request.TenantId, list, code, body.NameTr, body.NameEn, body.SortOrder, audit), ct)).ToHttp()))
            .RequirePermission("admin.code_lists:edit")
            .ProducesNoContentCommand();

        lists.MapPost("/{list}/entries/{code}/deactivate", async (string list, string code, CodeEntryActiveRequest body, IRequestContext request, ICommandHandler<SetCodeEntryActiveCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetCodeEntryActiveCommand(request.TenantId, list, code, false, audit), ct)).ToHttp()))
            .RequirePermission("admin.code_lists:deactivate")
            .ProducesNoContentCommand();

        lists.MapPost("/{list}/entries/{code}/activate", async (string list, string code, CodeEntryActiveRequest body, IRequestContext request, ICommandHandler<SetCodeEntryActiveCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetCodeEntryActiveCommand(request.TenantId, list, code, true, audit), ct)).ToHttp()))
            .RequirePermission("admin.code_lists:deactivate")
            .ProducesNoContentCommand();
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
