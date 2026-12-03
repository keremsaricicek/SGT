using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Reporting.Application;
using Sgt.Modules.Reporting.Application.Daily;
using Sgt.Modules.Reporting.Application.Live;
using Sgt.Modules.Reporting.Application.Panel;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Targets;
using Sgt.Modules.Reporting.Contracts;
using Sgt.Modules.Reporting.Infrastructure.Persistence;

namespace Sgt.Modules.Reporting.Infrastructure;

/// <summary>Raporlama diğer modüllerin sözleşmelerini birleştirir; kendi verisi yalnız hedef/bütçe önerileridir (Spec 030).</summary>
public static class ReportingInfrastructureModule
{
    public static IServiceCollection AddReportingModule(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddDbContext<ReportingDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", ReportingDbContext.Schema))
            .UseSnakeCaseNamingConvention());
        services.AddOutbox<ReportingDbContext>("Reporting");
        services.AddIntegrationEventType<PerformanceTargetChangedV1>();
        services.AddIntegrationEventType<ManagementAlertRaisedV1>();

        services.AddSingleton<ReportCache>();
        services.AddScoped<ILiveFloorSource, UnavailableLiveFloorSource>();
        services.AddScoped<ITargetRepository, TargetRepository>();
        services.AddScoped<IReportingOutbox, ReportingOutbox>();
        services.AddScoped<IReportingUnitOfWork, ReportingUnitOfWork>();

        services.AddScoped<IQueryHandler<GetDailySummaryQuery, DailySummary>, GetDailySummaryHandler>();
        services.AddScoped<IQueryHandler<GetLiveFloorQuery, LiveFloorView>, GetLiveFloorHandler>();
        services.AddScoped<IQueryHandler<GetManagementPanelQuery, Result<ManagementPanel>>, GetManagementPanelHandler>();
        services.AddScoped<ICommandHandler<ProposeTargetCommand, Guid>, ProposeTargetHandler>();
        services.AddScoped<ICommandHandler<DecideTargetCommand>, DecideTargetHandler>();
        services.AddScoped<IQueryHandler<ListTargetProposalsQuery, TargetProposalPage>, ListTargetProposalsHandler>();
        return services;
    }

    public static Task MigrateReportingDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<ReportingDbContext>().Database.MigrateAsync(ct);
    }
}
