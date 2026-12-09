using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.CasinoPlayer.Application.Birthdays;
using Sgt.Modules.CasinoPlayer.Application.Cards;
using Sgt.Modules.CasinoPlayer.Application.Documents;
using Sgt.Modules.CasinoPlayer.Application.Entry;
using Sgt.Modules.CasinoPlayer.Application.History;
using Sgt.Modules.CasinoPlayer.Application.Hosts;
using Sgt.Modules.CasinoPlayer.Application.Location;
using Sgt.Modules.CasinoPlayer.Application.Preferences;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.CasinoPlayer.Application.Restrictions;
using Sgt.Modules.CasinoPlayer.Application.Search;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Api;

public sealed record PlayerDetailsRequest(
    string FirstName, string LastName, DateOnly BirthDate, string Nationality, DocumentType DocumentType, string DocumentNumber, string? Phone, string ReasonCode)
{
    public PlayerDetails ToDetails() => new(FirstName, LastName, BirthDate, Nationality, DocumentType, DocumentNumber, Phone);
}

public sealed record IssueCardRequest(string CardNumber, string ReasonCode);

public sealed record AddRestrictionRequest(RestrictionType Type, string? Note, DateTimeOffset? Until, string ReasonCode);

public sealed record PlayerReasonRequest(string ReasonCode);

/// <summary>Belge yükleme; içerik base64'tür (en çok 5 MB dosya).</summary>
public sealed record UploadDocumentRequest(PlayerDocumentKind Kind, string FileName, string ContentType, string ContentBase64, string ReasonCode);

public sealed record UpdatePreferencesRequest(string? Drink, string? Table, string? Dealer, SmokingPreference Smoking, string? Notes, string ReasonCode);

/// <summary>Date verilmezse bugün (işletme günü).</summary>
public sealed record PublishBirthdaysRequest(DateOnly? Date, string ReasonCode);

/// <summary>CardNumber verilmezse ReadFromDevice true olmalıdır (okuyucu, X-Terminal terminali).</summary>
public sealed record CheckEntryRequest(string? CardNumber, bool ReadFromDevice, string ReasonCode);

public sealed record SetEntryAgeRequest(int MinimumAge, string ReasonCode);

/// <summary>HostUserId null ise host kaldırılır.</summary>
public sealed record AssignHostRequest(Guid? HostUserId, string ReasonCode);

/// <summary>Oyuncu ekranları (Spec 005). Her uç ilgili ekran yetkisini ister.</summary>
public static class CasinoPlayerEndpoints
{
    public static IEndpointRouteBuilder MapCasinoPlayerEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/players").RequireAuthorization(SgtClaims.Policy).WithTags("Players");

        api.MapGet("/", async (string? q, IRequestContext request, IQueryHandler<SearchPlayersQuery, IReadOnlyList<PlayerSummary>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new SearchPlayersQuery(request.TenantId, q ?? string.Empty), ct)))
            .RequirePermission("player.search:view")
            .Produces<IReadOnlyList<PlayerSummary>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/{playerId:guid}", async (Guid playerId, IRequestContext request, IQueryHandler<GetPlayerQuery, PlayerView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetPlayerQuery(request.TenantId, new PlayerId(playerId)), ct) is { } view
                ? Results.Ok(view)
                : ResultHttpExtensions.Problem(PlayerErrors.PlayerNotFound))
            .RequirePermission("player.profile:view")
            .Produces<PlayerView>(StatusCodes.Status200OK)
            .ProducesQueryProblems()
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapPost("/", async (PlayerDetailsRequest body, IRequestContext request, ICommandHandler<RegisterPlayerCommand, PlayerRegistered> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RegisterPlayerCommand(request.TenantId, body.ToDetails(), audit), ct))
                .ToHttp(r => Results.Created($"/api/v1/players/{r.PlayerId}", r))))
            .RequirePermission("player.profile:create")
            .Produces<PlayerRegistered>(StatusCodes.Status201Created)
            .ProducesCommandProblems();

        api.MapPut("/{playerId:guid}", async (Guid playerId, PlayerDetailsRequest body, IRequestContext request, ICommandHandler<UpdatePlayerDetailsCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new UpdatePlayerDetailsCommand(request.TenantId, new PlayerId(playerId), body.ToDetails(), audit), ct)).ToHttp()))
            .RequirePermission("player.profile:edit")
            .ProducesNoContentCommand();

        api.MapPost("/{playerId:guid}/cards", async (Guid playerId, IssueCardRequest body, IRequestContext request, ICommandHandler<IssuePlayerCardCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new IssuePlayerCardCommand(request.TenantId, new PlayerId(playerId), body.CardNumber, audit), ct)).ToHttp()))
            .RequirePermission("player.profile:issue_card")
            .ProducesNoContentCommand();

        api.MapPost("/{playerId:guid}/cards/cancel", async (Guid playerId, PlayerReasonRequest body, IRequestContext request, ICommandHandler<CancelPlayerCardCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CancelPlayerCardCommand(request.TenantId, new PlayerId(playerId), audit), ct)).ToHttp()))
            .RequirePermission("player.profile:cancel_card")
            .ProducesNoContentCommand();

        api.MapPost("/{playerId:guid}/restrictions", async (Guid playerId, AddRestrictionRequest body, IRequestContext request, ICommandHandler<AddPlayerRestrictionCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new AddPlayerRestrictionCommand(request.TenantId, new PlayerId(playerId), body.Type, body.Note, body.Until, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/players/{playerId}/restrictions/{id}", new CreatedId(id)))))
            .RequirePermission("player.restrictions:add")
            .ProducesCreatedCommand();

        api.MapGet("/{playerId:guid}/restrictions", async (Guid playerId, IRequestContext request, IQueryHandler<ListPlayerRestrictionsQuery, Result<IReadOnlyList<RestrictionHistoryView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListPlayerRestrictionsQuery(request.TenantId, new PlayerId(playerId)), ct)).ToHttp(Results.Ok))
            .RequirePermission("player.restrictions:view")
            .Produces<IReadOnlyList<RestrictionHistoryView>>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/restrictions", async (RestrictionType? type, IRequestContext request, IQueryHandler<ListActiveRestrictionsQuery, IReadOnlyList<ActiveRestrictionView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListActiveRestrictionsQuery(request.TenantId, type), ct)))
            .RequirePermission("player.restrictions:view")
            .Produces<IReadOnlyList<ActiveRestrictionView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{playerId:guid}/restrictions/{restrictionId:guid}/remove", async (Guid playerId, Guid restrictionId, PlayerReasonRequest body, IRequestContext request, ICommandHandler<RemovePlayerRestrictionCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RemovePlayerRestrictionCommand(request.TenantId, new PlayerId(playerId), restrictionId, audit), ct)).ToHttp()))
            .RequirePermission("player.restrictions:remove")
            .ProducesNoContentCommand();

        api.MapGet("/{playerId:guid}/history", async (Guid playerId, DateOnly from, DateOnly to, string? cursor, int? limit, IRequestContext request, IQueryHandler<GetPlayerHistoryQuery, Result<PlayerHistoryPage>> handler, CancellationToken ct) =>
            (await handler.Handle(new GetPlayerHistoryQuery(request.TenantId, new PlayerId(playerId), from, to, cursor, limit ?? 0), ct)).ToHttp(Results.Ok))
            .RequirePermission("player.history:view")
            .Produces<PlayerHistoryPage>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/{playerId:guid}/location", async (Guid playerId, IRequestContext request, IQueryHandler<LocatePlayerQuery, Result<IReadOnlyList<PlayerLocationView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new LocatePlayerQuery(request.TenantId, new PlayerId(playerId)), ct)).ToHttp(Results.Ok))
            .RequirePermission("player.locator:view")
            .Produces<IReadOnlyList<PlayerLocationView>>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPut("/{playerId:guid}/host", async (Guid playerId, AssignHostRequest body, IRequestContext request, ICommandHandler<AssignPlayerHostCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new AssignPlayerHostCommand(request.TenantId, new PlayerId(playerId), body.HostUserId is { } h ? new UserId(h) : null, audit), ct)).ToHttp()))
            .RequirePermission("player.host:assign")
            .ProducesNoContentCommand();

        api.MapGet("/{playerId:guid}/host", async (Guid playerId, IRequestContext request, IQueryHandler<GetPlayerHostQuery, Result<PlayerHostView>> handler, CancellationToken ct) =>
            (await handler.Handle(new GetPlayerHostQuery(request.TenantId, new PlayerId(playerId)), ct)).ToHttp(Results.Ok))
            .RequirePermission("player.host:view")
            .Produces<PlayerHostView>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/hosts/{hostUserId:guid}/players", async (Guid hostUserId, IRequestContext request, IQueryHandler<ListHostPlayersQuery, IReadOnlyList<HostPlayerView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListHostPlayersQuery(request.TenantId, new UserId(hostUserId)), ct)))
            .RequirePermission("player.host:view")
            .Produces<IReadOnlyList<HostPlayerView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{playerId:guid}/documents", async (Guid playerId, UploadDocumentRequest body, IRequestContext request, ICommandHandler<UploadPlayerDocumentCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                DecodeBase64(body.ContentBase64) is { } bytes
                    ? (await handler.Handle(new UploadPlayerDocumentCommand(request.TenantId, new PlayerId(playerId), body.Kind, body.FileName, body.ContentType, bytes, audit), ct))
                        .ToHttp(id => Results.Created($"/api/v1/players/{playerId}/documents/{id}", new CreatedId(id)))
                    : ResultHttpExtensions.Problem(InvalidBase64)))
            .RequirePermission("player.documents:upload")
            .ProducesCreatedCommand();

        api.MapGet("/{playerId:guid}/documents", async (Guid playerId, IRequestContext request, IQueryHandler<ListPlayerDocumentsQuery, Result<IReadOnlyList<DocumentView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListPlayerDocumentsQuery(request.TenantId, new PlayerId(playerId)), ct)).ToHttp(Results.Ok))
            .RequirePermission("player.documents:view")
            .Produces<IReadOnlyList<DocumentView>>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/{playerId:guid}/documents/{documentId:guid}/content", async (Guid playerId, Guid documentId, string reasonCode, IRequestContext request, ICommandHandler<DownloadPlayerDocumentCommand, PlayerDocumentFile> handler, CancellationToken ct) =>
            await WithReason(reasonCode, request, async audit =>
                (await handler.Handle(new DownloadPlayerDocumentCommand(request.TenantId, new PlayerId(playerId), documentId, audit), ct))
                .ToHttp(f => Results.File(f.Content, f.ContentType, f.FileName))))
            .RequirePermission("player.documents:download")
            .Produces<byte[]>(StatusCodes.Status200OK, "application/octet-stream")
            .ProducesCommandProblems();

        api.MapPost("/{playerId:guid}/documents/{documentId:guid}/archive", async (Guid playerId, Guid documentId, PlayerReasonRequest body, IRequestContext request, ICommandHandler<ArchivePlayerDocumentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ArchivePlayerDocumentCommand(request.TenantId, new PlayerId(playerId), documentId, audit), ct)).ToHttp()))
            .RequirePermission("player.documents:archive")
            .ProducesNoContentCommand();

        api.MapGet("/{playerId:guid}/preferences", async (Guid playerId, IRequestContext request, IQueryHandler<GetPlayerPreferencesQuery, Result<PreferencesView>> handler, CancellationToken ct) =>
            (await handler.Handle(new GetPlayerPreferencesQuery(request.TenantId, new PlayerId(playerId)), ct)).ToHttp(Results.Ok))
            .RequirePermission("player.preferences:view")
            .Produces<PreferencesView>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPut("/{playerId:guid}/preferences", async (Guid playerId, UpdatePreferencesRequest body, IRequestContext request, ICommandHandler<UpdatePlayerPreferencesCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new UpdatePlayerPreferencesCommand(
                    request.TenantId, new PlayerId(playerId), new PlayerPreferences(body.Drink, body.Table, body.Dealer, body.Smoking, body.Notes), audit), ct)).ToHttp()))
            .RequirePermission("player.preferences:edit")
            .ProducesNoContentCommand();

        api.MapGet("/birthdays", async (DateOnly from, int days, IRequestContext request, IQueryHandler<ListUpcomingBirthdaysQuery, Result<IReadOnlyList<UpcomingBirthdayView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListUpcomingBirthdaysQuery(request.TenantId, from, days), ct)).ToHttp(Results.Ok))
            .RequirePermission("player.birthdays:view")
            .Produces<IReadOnlyList<UpcomingBirthdayView>>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/birthdays/publish", async (PublishBirthdaysRequest body, IRequestContext request, IClock clock, ICommandHandler<PublishBirthdaysCommand, BirthdaysPublished> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new PublishBirthdaysCommand(request.TenantId, body.Date ?? clock.LocalToday(), audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("player.birthdays:publish")
            .Produces<BirthdaysPublished>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/entry/check", async (CheckEntryRequest body, IRequestContext request, ICommandHandler<CheckEntryCommand, EntryResult> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CheckEntryCommand(request.TenantId, body.CardNumber, body.ReadFromDevice, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("player.entry:check")
            .Produces<EntryResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/entry/settings", async (IRequestContext request, IQueryHandler<GetEntrySettingsQuery, EntrySettingsView> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetEntrySettingsQuery(request.TenantId), ct)))
            .RequirePermission("player.entry:view")
            .Produces<EntrySettingsView>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPut("/entry/settings", async (SetEntryAgeRequest body, IRequestContext request, ICommandHandler<SetEntryMinimumAgeCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetEntryMinimumAgeCommand(request.TenantId, body.MinimumAge, audit), ct)).ToHttp()))
            .RequirePermission("player.entry:configure")
            .ProducesNoContentCommand();

        return app;
    }

    private static readonly Error InvalidBase64 = new("Player.FileEncodingInvalid", "Dosya içeriği geçerli base64 olmalıdır.");

    private static byte[]? DecodeBase64(string? value)
    {
        try
        {
            return Convert.FromBase64String(value ?? string.Empty);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
