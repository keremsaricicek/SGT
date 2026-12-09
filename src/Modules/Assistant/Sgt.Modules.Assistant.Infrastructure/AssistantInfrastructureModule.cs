using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Assistant.Application;
using Sgt.Modules.Assistant.Application.Actions;
using Sgt.Modules.Assistant.Application.Chat;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Application.Stays;
using Sgt.Modules.Assistant.Application.Tools;
using Sgt.Modules.Assistant.Contracts;
using Sgt.Modules.Assistant.Domain;
using Sgt.Modules.Assistant.Infrastructure.Models;
using Sgt.Modules.Assistant.Infrastructure.Persistence;

namespace Sgt.Modules.Assistant.Infrastructure;

/// <summary>Casino asistanı (Spec 048-050). Model yerel çalışır; hiçbir dış servis çağrısı yoktur.</summary>
public static class AssistantInfrastructureModule
{
    public static IServiceCollection AddAssistantModule(this IServiceCollection services, string connectionString, int? historyRetentionDays = null, int? stayNoteRetentionMonths = null, int? toolCallRetentionMonths = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddDbContext<AssistantDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", AssistantDbContext.Schema))
            .UseSnakeCaseNamingConvention());
        services.AddOutbox<AssistantDbContext>("Assistant");
        services.AddIntegrationEventType<AssistantToolCalledV1>();
        services.AddIntegrationEventType<AssistantActionChangedV1>();
        services.AddIntegrationEventType<StayRequestChangedV1>();
        services.AddIntegrationEventType<StayRequestApprovedV1>();

        services.AddSingleton(new AssistantSettings(historyRetentionDays is > 0 ? historyRetentionDays.Value : 30, stayNoteRetentionMonths is > 0 ? stayNoteRetentionMonths.Value : 24, toolCallRetentionMonths is > 0 ? toolCallRetentionMonths : null));
        services.AddIntegrationEventType<AssistantRetentionRunV1>();
        services.AddScoped<IRetentionMasker, RetentionMasker>();
        services.AddSingleton<IRateLimiter, SlidingWindowRateLimiter>();
        services.AddSingleton<ILocalModel, RuleBasedLocalModel>();

        services.AddScoped<IAssistantSessionRepository, SessionRepository>();
        services.AddScoped<IToolCallLog, ToolCallLog>();
        services.AddScoped<IProposalRepository, ProposalRepository>();
        services.AddScoped<IStayRequestRepository, StayRequestRepository>();
        services.AddScoped<IWorkItemRepository, WorkItemRepository>();
        services.AddScoped<IAssistantOutbox, AssistantOutbox>();
        services.AddScoped<IAssistantUnitOfWork, AssistantUnitOfWork>();

        services.AddScoped<IAssistantTool, DailySummaryTool>();
        services.AddScoped<IAssistantTool, LiveFloorTool>();
        services.AddScoped<IAssistantTool, PlayerStatusTool>();
        services.AddScoped<ToolRegistry>();
        services.AddScoped<ToolRunner>();

        services.AddScoped<CreateStayRequestHandler>();
        services.AddScoped<IActionExecutor, StayRequestActionExecutor>();
        services.AddScoped<ActionRegistry>();
        services.AddScoped<ActionEvents>();
        services.AddScoped<ProposalService>();
        services.AddScoped<AssistantTurn>();

        services.AddScoped<ICommandHandler<AskAssistantCommand, AssistantReply>, AskAssistantHandler>();
        services.AddScoped<IQueryHandler<ListSessionsQuery, IReadOnlyList<SessionSummary>>, ListSessionsHandler>();
        services.AddScoped<IQueryHandler<GetSessionQuery, Result<SessionView>>, GetSessionHandler>();
        services.AddScoped<ICommandHandler<DeleteSessionCommand>, DeleteSessionHandler>();
        services.AddScoped<ICommandHandler<AskByVoiceCommand, AssistantReply>, AskByVoiceHandler>();
        services.AddScoped<ICommandHandler<PurgeHistoryCommand, PurgeHistoryResult>, PurgeHistoryHandler>();
        services.AddScoped<ICommandHandler<RunRetentionCommand, RunRetentionResult>, RunRetentionHandler>();
        services.AddScoped<ICommandHandler<ConfirmActionCommand, Guid>, ConfirmActionHandler>();
        services.AddScoped<ICommandHandler<CancelActionCommand>, CancelActionHandler>();
        services.AddScoped<ICommandHandler<CreateStayRequestCommand, Guid>>(sp => sp.GetRequiredService<CreateStayRequestHandler>());
        services.AddScoped<ICommandHandler<DecideStayRequestCommand>, DecideStayRequestHandler>();
        services.AddScoped<IQueryHandler<ListStayRequestsQuery, StayRequestPage>, ListStayRequestsHandler>();
        services.AddScoped<IQueryHandler<ListWorkItemsQuery, WorkItemPage>, ListWorkItemsHandler>();
        services.AddScoped<ICommandHandler<CompleteWorkItemCommand>, CompleteWorkItemHandler>();
        return services;
    }

    public static Task MigrateAssistantDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<AssistantDbContext>().Database.MigrateAsync(ct);
    }
}
