using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Reporting.Application;
using Sgt.Modules.Reporting.Application.Daily;
using Sgt.Modules.Reporting.Application.Export;
using Sgt.Modules.Reporting.Application.Live;
using Sgt.Modules.Reporting.Application.Panel;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Application.Official;
using Sgt.Modules.Reporting.Application.Targets;
using Sgt.Modules.Reporting.Contracts;
using Sgt.Modules.Reporting.Infrastructure.Persistence;
using Sgt.Modules.Reporting.Infrastructure.Rendering;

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
        services.AddIntegrationEventType<ReportExportedV1>();
        services.AddIntegrationEventType<OfficialSettingsChangedV1>();

        services.AddSingleton<ReportCache>();
        services.AddScoped<ILiveFloorSource, GamingFloorLiveSource>();
        services.AddScoped<ITargetRepository, TargetRepository>();
        services.AddScoped<IOfficialSettingsRepository, OfficialSettingsRepository>();
        services.AddPendingApprovalSource();
        services.AddScoped<IReportingOutbox, ReportingOutbox>();
        services.AddScoped<IReportingUnitOfWork, ReportingUnitOfWork>();

        services.AddScoped<IQueryHandler<GetDailySummaryQuery, DailySummary>, GetDailySummaryHandler>();
        services.AddScoped<IQueryHandler<GetLiveFloorQuery, LiveFloorView>, GetLiveFloorHandler>();
        services.AddScoped<IQueryHandler<GetManagementPanelQuery, Result<ManagementPanel>>, GetManagementPanelHandler>();
        services.AddScoped<ICommandHandler<ProposeTargetCommand, Guid>, ProposeTargetHandler>();
        services.AddScoped<ICommandHandler<DecideTargetCommand>, DecideTargetHandler>();
        services.AddScoped<ICommandHandler<ProposeOfficialSettingsCommand, Guid>, ProposeOfficialSettingsHandler>();
        services.AddScoped<ICommandHandler<DecideOfficialSettingsCommand>, DecideOfficialSettingsHandler>();
        services.AddScoped<IQueryHandler<GetOfficialSettingsQuery, OfficialSettingsView>, GetOfficialSettingsHandler>();
        services.AddScoped<IQueryHandler<ListOfficialSettingsProposalsQuery, OfficialSettingsProposalPage>, ListOfficialSettingsProposalsHandler>();
        services.AddScoped<IReportDefinition, CashThresholdReport>();
        services.AddScoped<IReportDefinition, OfficialCashReport>();
        services.AddScoped<IQueryHandler<ListTargetProposalsQuery, TargetProposalPage>, ListTargetProposalsHandler>();
        services.AddReportDefinitions();
        return services;
    }

    private static void AddReportDefinitions(this IServiceCollection services)
    {
        services.AddScoped<IPlayerValueSource, PlayerValueSource>();
        services.AddScoped<IHostActivitySource, HostActivitySource>();
        services.AddScoped<IFbReportSource, FbReportSource>();
        services.AddScoped<IAccountingReportSource, AccountingReportSource>();
        services.AddScoped<IHrReportSource, HrReportSource>();
        services.AddScoped<IReconciliationSource, CageReconciliationSource>();
        services.AddScoped<IReconciliationSource, DropReconciliationSource>();
        foreach (var area in new[] { ReconciliationArea.Accounting, ReconciliationArea.FoodBeverage, ReconciliationArea.Folio })
        {
            services.AddScoped<IReconciliationSource>(_ => new UnavailableReconciliationSource(area));
        }

        services.AddScoped<IReportDefinition, CageReport>();
        services.AddScoped<IReportDefinition, DropHoldReport>();
        services.AddScoped<IReportDefinition, TablePerformanceReport>();
        services.AddScoped<IReportDefinition, SlotPerformanceReport>();
        services.AddScoped<IReportDefinition, PlayerValueReport>();
        services.AddScoped<IReportDefinition, HostReport>();
        services.AddScoped<IReportDefinition, ReconciliationReport>();
        services.AddScoped<IReportDefinition, FbReport>();
        services.AddScoped<IReportDefinition, AccountingSummaryReport>();
        services.AddScoped<IReportDefinition, HrSummaryReport>();
        services.AddScoped<IReportDefinition, HotelArrivalsReport>();
        services.AddScoped<IReportDefinition, HotelDeparturesReport>();
        services.AddScoped<IReportDefinition, HotelOccupancyReport>();
        services.AddScoped<IReportDefinition, HotelRevenueReport>();
        services.AddScoped<IReportDefinition, HotelRevenueManagementReport>();
        services.AddScoped<IReportDefinition, HotelPickupReport>();
        services.AddScoped<IReportDefinition, HotelDayEndReport>();
        services.AddScoped<ReportCatalog>();
        services.AddScoped<ReportRunner>();
        services.AddScoped<IQueryHandler<RunReportQuery, Result<ReportPage>>, RunReportHandler>();

        services.AddScoped<IExportJobRepository, ExportJobRepository>();
        services.AddSingleton<IReportRenderer, CsvReportRenderer>();
        services.AddSingleton<IReportRenderer, XlsxReportRenderer>();
        services.AddSingleton<IReportRenderer, PdfReportRenderer>();
        services.AddScoped<ICommandHandler<RequestExportCommand, Guid>, RequestExportHandler>();
        services.AddScoped<IQueryHandler<GetExportQuery, Result<ExportJobView>>, GetExportHandler>();
        services.AddScoped<ICommandHandler<DownloadExportCommand, ExportFile>, DownloadExportHandler>();
        services.AddScoped<ICommandHandler<ProcessExportCommand>, ProcessExportHandler>();
        services.AddHostedService<ExportWorkerService>();
    }

    public static Task MigrateReportingDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<ReportingDbContext>().Database.MigrateAsync(ct);
    }
}
