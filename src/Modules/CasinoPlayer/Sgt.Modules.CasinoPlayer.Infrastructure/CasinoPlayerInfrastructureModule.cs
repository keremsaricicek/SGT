using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.CasinoPlayer.Application.Birthdays;
using Sgt.Modules.CasinoPlayer.Application.Cards;
using Sgt.Modules.CasinoPlayer.Application.Documents;
using Sgt.Modules.CasinoPlayer.Application.Entry;
using Sgt.Modules.CasinoPlayer.Application.History;
using Sgt.Modules.CasinoPlayer.Application.Hosts;
using Sgt.Modules.CasinoPlayer.Application.Location;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Application.Preferences;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.CasinoPlayer.Application.Restrictions;
using Sgt.Modules.CasinoPlayer.Application.Search;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Infrastructure.Devices;
using Sgt.Modules.CasinoPlayer.Infrastructure.Location;
using Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

namespace Sgt.Modules.CasinoPlayer.Infrastructure;

/// <summary>CasinoPlayer kayıtları. Host, <see cref="IPersonalDataProtector"/> kaydını ayrıca yapar (ADR-0005).</summary>
public static class CasinoPlayerInfrastructureModule
{
    public static IServiceCollection AddCasinoPlayerModule(this IServiceCollection services, string connectionString, string? documentRoot, bool allowTemporaryDocumentRoot = false)
    {
        services.AddDbContext<PlayerDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", PlayerDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<PlayerDbContext>("CasinoPlayer");
        services.AddIntegrationEventType<PlayerChangedV1>();
        services.AddIntegrationEventType<PlayerBirthdayV1>();
        services.AddIntegrationEventType<EntrySettingsChangedV1>();

        services.AddScoped<PlayerMapping>();
        services.AddScoped<TrackedPlayers>();
        services.AddScoped<IPlayerRepository, PlayerRepository>();
        services.AddScoped<IPlayerUnitOfWork, PlayerUnitOfWork>();
        services.AddScoped<IPlayerStatusQuery, PlayerStatusQuery>();
        services.AddScoped<IPlayerCardQuery, PlayerCardQuery>();
        services.AddScoped<IPlayerNameQuery, PlayerNameQuery>();
        services.AddScoped<IPlayerDocumentMatchQuery, PlayerDocumentMatchQuery>();
        services.AddSingleton<IPlayerDocumentStore>(new FileSystemPlayerDocumentStore(
            DocumentRootPolicy.Resolve(documentRoot, allowTemporaryDocumentRoot)));
        services.AddScoped<IEntrySettingsStore, EntrySettingsStore>();
        services.TryAddScoped<ICardReader, UnconfiguredCardReader>();
        services.AddScoped<IBirthdayJournal, BirthdayJournal>();
        services.AddScoped<IHostPortfolioQuery, HostPortfolioQuery>();
        services.AddScoped<IPlayerReportQuery, PlayerReportQuery>();
        services.AddScoped<IPlayerHistoryReader, PlayerHistoryReader>();
        services.AddScoped<IPlayerLocationSource, TablePlayerLocationSource>();

        services.AddScoped<ICommandHandler<RegisterPlayerCommand, PlayerRegistered>, RegisterPlayerHandler>();
        services.AddScoped<ICommandHandler<UpdatePlayerDetailsCommand>, UpdatePlayerDetailsHandler>();
        services.AddScoped<ICommandHandler<IssuePlayerCardCommand>, IssuePlayerCardHandler>();
        services.AddScoped<ICommandHandler<CancelPlayerCardCommand>, CancelPlayerCardHandler>();
        services.AddScoped<ICommandHandler<AddPlayerRestrictionCommand, Guid>, AddPlayerRestrictionHandler>();
        services.AddScoped<ICommandHandler<RemovePlayerRestrictionCommand>, RemovePlayerRestrictionHandler>();
        services.AddScoped<IQueryHandler<GetPlayerQuery, PlayerView?>, GetPlayerHandler>();
        services.AddScoped<IQueryHandler<SearchPlayersQuery, IReadOnlyList<PlayerSummary>>, SearchPlayersHandler>();
        services.AddScoped<ICommandHandler<AssignPlayerHostCommand>, AssignPlayerHostHandler>();
        services.AddScoped<IQueryHandler<ListHostPlayersQuery, IReadOnlyList<HostPlayerView>>, ListHostPlayersHandler>();
        services.AddScoped<IQueryHandler<GetPlayerHostQuery, Result<PlayerHostView>>, GetPlayerHostHandler>();
        services.AddScoped<IQueryHandler<GetPlayerHistoryQuery, Result<PlayerHistoryPage>>, GetPlayerHistoryHandler>();
        services.AddScoped<IQueryHandler<LocatePlayerQuery, Result<IReadOnlyList<PlayerLocationView>>>, LocatePlayerHandler>();
        services.AddScoped<ICommandHandler<UploadPlayerDocumentCommand, Guid>, UploadPlayerDocumentHandler>();
        services.AddScoped<ICommandHandler<DownloadPlayerDocumentCommand, PlayerDocumentFile>, DownloadPlayerDocumentHandler>();
        services.AddScoped<ICommandHandler<ArchivePlayerDocumentCommand>, ArchivePlayerDocumentHandler>();
        services.AddScoped<IQueryHandler<ListPlayerDocumentsQuery, Result<IReadOnlyList<DocumentView>>>, ListPlayerDocumentsHandler>();
        services.AddScoped<IQueryHandler<ListPlayerRestrictionsQuery, Result<IReadOnlyList<RestrictionHistoryView>>>, ListPlayerRestrictionsHandler>();
        services.AddScoped<IQueryHandler<ListActiveRestrictionsQuery, IReadOnlyList<ActiveRestrictionView>>, ListActiveRestrictionsHandler>();
        services.AddScoped<ICommandHandler<UpdatePlayerPreferencesCommand>, UpdatePlayerPreferencesHandler>();
        services.AddScoped<IQueryHandler<GetPlayerPreferencesQuery, Result<PreferencesView>>, GetPlayerPreferencesHandler>();
        services.AddScoped<ICommandHandler<PublishBirthdaysCommand, BirthdaysPublished>, PublishBirthdaysHandler>();
        services.AddScoped<IQueryHandler<ListUpcomingBirthdaysQuery, Result<IReadOnlyList<UpcomingBirthdayView>>>, ListUpcomingBirthdaysHandler>();
        services.AddScoped<ICommandHandler<CheckEntryCommand, EntryResult>, CheckEntryHandler>();
        services.AddScoped<ICommandHandler<SetEntryMinimumAgeCommand>, SetEntryMinimumAgeHandler>();
        services.AddScoped<IQueryHandler<GetEntrySettingsQuery, EntrySettingsView>, GetEntrySettingsHandler>();
        return services;
    }

    public static Task MigrateCasinoPlayerDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<PlayerDbContext>().Database.MigrateAsync(ct);
    }
}
