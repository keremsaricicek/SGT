using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Credentials;
using Sgt.Modules.HumanResources.Application.Attendance;
using Sgt.Modules.HumanResources.Application.Casino;
using Sgt.Modules.HumanResources.Application.Documents;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Application.Leave;
using Sgt.Modules.HumanResources.Application.Payroll;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Application.Scheduling;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;
using Sgt.Modules.HumanResources.Infrastructure.Devices;
using Sgt.Modules.HumanResources.Infrastructure.Persistence;

namespace Sgt.Modules.HumanResources.Infrastructure;

/// <summary>İK kayıtları. Host, <see cref="IPersonalDataProtector"/> kaydını ayrıca yapar (ADR-0005).</summary>
public static class HumanResourcesInfrastructureModule
{
    public static IServiceCollection AddHumanResourcesModule(this IServiceCollection services, string connectionString, string? documentRoot, bool allowTemporaryDocumentRoot = false, bool simulatedCardReader = false, int? reportMinGroupSize = null, int? anonymizationRetentionYears = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddPendingApprovalSource();
        services.AddDbContext<HrDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", HrDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddSingleton(new HrRetentionOptions(anonymizationRetentionYears is >= 0 ? anonymizationRetentionYears : null));
        services.AddSingleton(new HrReportOptions(Math.Max(2, reportMinGroupSize ?? HrReportOptions.DefaultMinGroupSize)));
        services.AddOutbox<HrDbContext>("HumanResources");
        services.AddIntegrationEventType<StaffChangedV1>();
        services.AddIntegrationEventType<StaffCredentialExpiringV1>();
        services.AddIntegrationEventType<PayrollPaidV1>();
        services.AddIntegrationEventType<StaffAdvanceApprovedV1>();
        services.AddIntegrationEventType<TroncDistributedV1>();
        services.AddIntegrationEventType<PayrollChangedV1>();
        services.AddIntegrationEventType<StaffGamingBanChangedV1>();

        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<EmployeeOnboarding>();
        services.AddScoped<IEmployeeDocumentRepository, EmployeeDocumentRepository>();
        services.AddScoped<ICredentialRepository, CredentialRepository>();
        services.AddScoped<IHrOutbox, HrOutbox>();
        services.AddScoped<IHrReportQuery, HrReportQuery>();
        services.AddScoped<PendingErasures>();
        services.AddScoped<IEmployeeDataEraser, EmployeeDataEraser>();
        services.AddScoped<IHrUnitOfWork, HrUnitOfWork>();
        services.AddScoped<IHiringGuard, BlacklistHiringGuard>();
        services.AddSingleton<IEmployeeDocumentStore>(new FileSystemEmployeeDocumentStore(DocumentRootPolicy.Resolve(documentRoot, allowTemporaryDocumentRoot)));

        services.AddScoped<ICommandHandler<HireEmployeeCommand, EmployeeHired>, HireEmployeeHandler>();
        services.AddScoped<ICommandHandler<UpdateEmployeeCommand>, UpdateEmployeeHandler>();
        services.AddScoped<ICommandHandler<TerminateEmployeeCommand>, TerminateEmployeeHandler>();
        services.AddScoped<IEmployeeAnonymizationRepository, EmployeeAnonymizationRepository>();
        services.AddScoped<ICommandHandler<RequestEmployeeAnonymizationCommand, Guid>, RequestEmployeeAnonymizationHandler>();
        services.AddScoped<ICommandHandler<DecideEmployeeAnonymizationCommand>, DecideEmployeeAnonymizationHandler>();
        services.AddScoped<IQueryHandler<ListEmployeeAnonymizationsQuery, IReadOnlyList<EmployeeAnonymizationView>>, ListEmployeeAnonymizationsHandler>();
        services.AddScoped<ICommandHandler<DefineContractCommand, Guid>, DefineContractHandler>();
        services.AddScoped<IQueryHandler<GetEmployeeQuery, EmployeeView?>, GetEmployeeHandler>();
        services.AddScoped<IQueryHandler<ListEmployeesQuery, Result<Page<EmployeeListItem>>>, ListEmployeesHandler>();
        services.AddScoped<IQueryHandler<LookupEmployeesQuery, Result<Page<EmployeeLookupItem>>>, LookupEmployeesHandler>();
        services.AddScoped<IQueryHandler<ListContractsQuery, Result<IReadOnlyList<ContractView>>>, ListContractsHandler>();

        services.AddScoped<ICommandHandler<UploadEmployeeDocumentCommand, Guid>, UploadEmployeeDocumentHandler>();
        services.AddScoped<ICommandHandler<DownloadEmployeeDocumentCommand, EmployeeDocumentFile>, DownloadEmployeeDocumentHandler>();
        services.AddScoped<ICommandHandler<ArchiveEmployeeDocumentCommand>, ArchiveEmployeeDocumentHandler>();
        services.AddScoped<IQueryHandler<ListEmployeeDocumentsQuery, Result<IReadOnlyList<EmployeeDocumentView>>>, ListEmployeeDocumentsHandler>();

        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<IStaffCardRepository, StaffCardRepository>();
        services.AddScoped<IAttendanceRepository, AttendanceRepository>();
        services.AddScoped<ILeaveRepository, LeaveRepository>();
        services.AddScoped<IOvertimeRepository, OvertimeRepository>();
        if (simulatedCardReader)
        {
            var reader = new SimulatedStaffCardReader();
            services.AddSingleton(reader);
            services.AddSingleton<IStaffCardReader>(reader);
        }
        else
        {
            services.AddSingleton<IStaffCardReader, UnconfiguredStaffCardReader>();
        }

        services.AddScoped<CardResolver>();
        services.AddScoped<AttendanceRecorder>();
        services.AddScoped<ICommandHandler<PlanShiftCommand, Guid>, PlanShiftHandler>();
        services.AddScoped<ICommandHandler<CancelShiftCommand>, CancelShiftHandler>();
        services.AddScoped<IQueryHandler<ListShiftsQuery, Result<Page<ShiftView>>>, ListShiftsHandler>();
        services.AddScoped<ICommandHandler<AssignStaffCardCommand, Guid>, AssignStaffCardHandler>();
        services.AddScoped<ICommandHandler<CancelStaffCardCommand>, CancelStaffCardHandler>();
        services.AddScoped<ICommandHandler<ClockByCardCommand, AttendanceResult>, ClockByCardHandler>();
        services.AddScoped<ICommandHandler<CorrectAttendanceCommand, AttendanceResult>, CorrectAttendanceHandler>();
        services.AddScoped<IQueryHandler<ListAttendanceQuery, Result<Page<AttendanceView>>>, ListAttendanceHandler>();
        services.AddScoped<ICommandHandler<RequestLeaveCommand, Guid>, RequestLeaveHandler>();
        services.AddScoped<ICommandHandler<DecideLeaveCommand>, DecideLeaveHandler>();
        services.AddScoped<IQueryHandler<ListLeavesQuery, Result<Page<LeaveView>>>, ListLeavesHandler>();
        services.AddScoped<ICommandHandler<RequestOvertimeCommand, Guid>, RequestOvertimeHandler>();
        services.AddScoped<ICommandHandler<DecideOvertimeCommand>, DecideOvertimeHandler>();
        services.AddScoped<IQueryHandler<ListOvertimeQuery, Result<Page<OvertimeView>>>, ListOvertimeHandler>();

        services.AddScoped<IPayrollRatesRepository, PayrollRatesRepository>();
        services.AddScoped<IAdvanceRepository, AdvanceRepository>();
        services.AddScoped<IDeductionRepository, DeductionRepository>();
        services.AddScoped<ITroncRepository, TroncRepository>();
        services.AddScoped<IPayrollRunRepository, PayrollRunRepository>();
        services.AddScoped<IPayrollInputReader, PayrollInputReader>();
        services.AddScoped<IPayrollCancellationRepository, PayrollCancellationRepository>();
        services.AddScoped<ICommandHandler<RequestCancellationCommand, Guid>, RequestCancellationHandler>();
        services.AddScoped<ICommandHandler<DecideCancellationCommand>, DecideCancellationHandler>();
        services.AddScoped<IQueryHandler<ListCancellationsQuery, Result<Page<CancellationView>>>, ListCancellationsHandler>();
        services.AddScoped<ICommandHandler<ProposePayrollRatesCommand, Guid>, ProposePayrollRatesHandler>();
        services.AddScoped<ICommandHandler<DecidePayrollRatesCommand>, DecidePayrollRatesHandler>();
        services.AddScoped<IQueryHandler<GetActiveRatesQuery, RatesView?>, GetActiveRatesHandler>();
        services.AddScoped<IQueryHandler<ListPayrollRatesQuery, Result<Page<RatesView>>>, ListPayrollRatesHandler>();
        services.AddScoped<ICommandHandler<RequestAdvanceCommand, Guid>, RequestAdvanceHandler>();
        services.AddScoped<ICommandHandler<DecideAdvanceCommand>, DecideAdvanceHandler>();
        services.AddScoped<IQueryHandler<ListAdvancesQuery, Result<Page<AdvanceView>>>, ListAdvancesHandler>();
        services.AddScoped<ICommandHandler<RequestDeductionCommand, Guid>, RequestDeductionHandler>();
        services.AddScoped<ICommandHandler<DecideDeductionCommand>, DecideDeductionHandler>();
        services.AddScoped<IQueryHandler<ListDeductionsQuery, Result<Page<DeductionView>>>, ListDeductionsHandler>();
        services.AddScoped<ICommandHandler<CreateTroncCommand, Guid>, CreateTroncHandler>();
        services.AddScoped<ICommandHandler<DecideTroncCommand>, DecideTroncHandler>();
        services.AddScoped<IQueryHandler<GetTroncQuery, TroncView?>, GetTroncHandler>();
        services.AddScoped<IQueryHandler<ListTroncQuery, Result<Page<TroncView>>>, ListTroncHandler>();
        services.AddScoped<ICommandHandler<CreatePayrollRunCommand, Guid>, CreatePayrollRunHandler>();
        services.AddScoped<ICommandHandler<DecidePayrollRunCommand>, DecidePayrollRunHandler>();
        services.AddScoped<ICommandHandler<PayPayrollRunCommand>, PayPayrollRunHandler>();
        services.AddScoped<IQueryHandler<GetPayrollRunQuery, PayrollRunView?>, GetPayrollRunHandler>();
        services.AddScoped<IQueryHandler<ListPayrollRunsQuery, Result<Page<PayrollRunView>>>, ListPayrollRunsHandler>();
        services.AddScoped<IQueryHandler<ListPayrollLinesQuery, Result<Page<PayrollLineView>>>, ListPayrollLinesHandler>();

        services.AddScoped<IGamingBanRepository, GamingBanRepository>();
        services.AddScoped<IBlacklistRepository, BlacklistRepository>();
        services.AddScoped<IBackgroundCheckRepository, BackgroundCheckRepository>();
        services.AddScoped<IPerformanceRepository, PerformanceRepository>();
        services.AddScoped<IDisciplineRepository, DisciplineRepository>();
        services.AddScoped<ICandidateRepository, CandidateRepository>();
        services.AddScoped<IPlayerDirectory, PlayerDirectory>();
        services.AddScoped<IStaffGamingBanQuery, StaffGamingBanQuery>();
        services.AddScoped<ICommandHandler<LinkPlayerCommand>, LinkPlayerHandler>();
        services.AddScoped<ICommandHandler<AddGamingBanCommand, Guid>, AddGamingBanHandler>();
        services.AddScoped<ICommandHandler<RemoveGamingBanCommand>, RemoveGamingBanHandler>();
        services.AddScoped<IQueryHandler<ListGamingBansQuery, Result<Page<GamingBanView>>>, ListGamingBansHandler>();
        services.AddScoped<ICommandHandler<AddBlacklistCommand, Guid>, AddBlacklistHandler>();
        services.AddScoped<ICommandHandler<RemoveBlacklistCommand>, RemoveBlacklistHandler>();
        services.AddScoped<IQueryHandler<ListBlacklistQuery, Result<Page<BlacklistView>>>, ListBlacklistHandler>();
        services.AddScoped<ICommandHandler<RecordBackgroundCheckCommand, Guid>, RecordBackgroundCheckHandler>();
        services.AddScoped<IQueryHandler<ListBackgroundChecksQuery, Result<Page<BackgroundCheckView>>>, ListBackgroundChecksHandler>();
        services.AddScoped<ICommandHandler<RecordPerformanceCommand, Guid>, RecordPerformanceHandler>();
        services.AddScoped<IQueryHandler<ListPerformanceQuery, Result<Page<PerformanceView>>>, ListPerformanceHandler>();
        services.AddScoped<ICommandHandler<RecordDisciplineCommand, Guid>, RecordDisciplineHandler>();
        services.AddScoped<IQueryHandler<ListDisciplineQuery, Result<Page<DisciplineView>>>, ListDisciplineHandler>();
        services.AddScoped<ICommandHandler<AddCandidateCommand, Guid>, AddCandidateHandler>();
        services.AddScoped<ICommandHandler<MoveCandidateCommand>, MoveCandidateHandler>();
        services.AddScoped<ICommandHandler<HireCandidateCommand, EmployeeHired>, HireCandidateHandler>();
        services.AddScoped<IQueryHandler<GetCandidateQuery, CandidateView?>, GetCandidateHandler>();
        services.AddScoped<IQueryHandler<ListCandidatesQuery, Result<Page<CandidateListItem>>>, ListCandidatesHandler>();

        services.AddScoped<ICommandHandler<RecordCredentialCommand, Guid>, RecordCredentialHandler>();
        services.AddScoped<IQueryHandler<ListCredentialsQuery, Result<IReadOnlyList<CredentialView>>>, ListCredentialsHandler>();
        services.AddScoped<ICommandHandler<PublishCredentialAlertsCommand, CredentialAlertsPublished>, PublishCredentialAlertsHandler>();
        return services;
    }

    public static Task MigrateHumanResourcesDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<HrDbContext>().Database.MigrateAsync(ct);
    }
}
