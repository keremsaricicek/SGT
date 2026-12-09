using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Accounting.Application;
using Sgt.Modules.Accounting.Application.Chart;
using Sgt.Modules.Accounting.Application.Journals;
using Sgt.Modules.Accounting.Application.Mapping;
using Sgt.Modules.Accounting.Application.Periods;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Application.Reports;
using Sgt.Modules.Accounting.Contracts;
using Sgt.Modules.Accounting.Infrastructure.Persistence;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.Accounting.Infrastructure;

public static class AccountingInfrastructureModule
{
    /// <param name="idKeyBase64">Otomatik/ters kayıt kimliklerini türeten anahtarlı HMAC sırrı (<c>Security:AccountingIdKey</c>, base64, en az 32 bayt).</param>
    public static IServiceCollection AddAccountingModule(this IServiceCollection services, string connectionString, string? idKeyBase64)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton(DeterministicIds.FromBase64(idKeyBase64));
        services.AddPendingApprovalSource();
        services.AddDbContext<AccountingDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", AccountingDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<AccountingDbContext>("Accounting");
        services.AddIntegrationEventType<AccountingChangedV1>();

        services.AddScoped<TrackedAccounting>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IJournalRepository, JournalRepository>();
        services.AddScoped<IReversalRepository, ReversalRepository>();
        services.AddScoped<IMappingRepository, MappingRepository>();
        services.AddScoped<ISuspenseRepository, SuspenseRepository>();
        services.AddScoped<IPeriodRepository, PeriodRepository>();
        services.AddScoped<IPeriodReopeningRepository, PeriodReopeningRepository>();
        services.AddScoped<IAccountingOutbox, AccountingOutbox>();
        services.AddScoped<IAccountingInbox, AccountingInbox>();
        services.AddScoped<IAccountingUnitOfWork, AccountingUnitOfWork>();
        services.AddScoped<IReportReader, ReportReader>();
        services.AddScoped<Sgt.Modules.Accounting.Contracts.IAccountingSummaryQuery, AccountingSummaryQuery>();

        services.AddScoped<JournalPoster>();
        services.AddScoped<AccountValidator>();
        services.AddScoped<MappingValidator>();
        services.AddScoped<SuspenseRecorder>();
        services.AddScoped<AutoPoster>();
        services.AddScoped<IAutoPoster>(sp => sp.GetRequiredService<AutoPoster>());
        services.AddScoped<ISourceKeyCatalog, SourceKeyCatalog>();

        AddConsumer<PlayerAccountChangedV1, PlayerAccountPostingConsumer>(services);
        AddConsumer<MarkerChangedV1, MarkerPostingConsumer>(services);
        AddConsumer<CashCompPayoutChangedV1, CashCompPaidPostingConsumer>(services);
        AddConsumer<CashCompGrantedV1, CashCompGrantedPostingConsumer>(services);
        AddConsumer<VaultOperationChangedV1, VaultPostingConsumer>(services);
        AddConsumer<FbCashReceivedV1, FbCashPostingConsumer>(services);
        AddConsumer<FbCompRedeemedV1, FbCompPostingConsumer>(services);
        AddConsumer<FbRoomChargeRequestedV1, FbRoomChargePostingConsumer>(services);
        AddConsumer<HotelFolioChangedV1, HotelFolioPostingConsumer>(services);
        AddConsumer<HotelCityLedgerChangedV1, HotelCityLedgerPostingConsumer>(services);
        AddConsumer<FbRoomChargeRejectedV1, FbRoomChargeRejectedPostingConsumer>(services);
        AddConsumer<FbPaymentCorrectedV1, FbPaymentCorrectedPostingConsumer>(services);
        AddConsumer<PayrollPaidV1, PayrollPaidPostingConsumer>(services);
        AddConsumer<StaffAdvanceApprovedV1, StaffAdvancePostingConsumer>(services);
        AddConsumer<TroncDistributedV1, TroncPostingConsumer>(services);

        services.AddScoped<ICommandHandler<DefineAccountCommand>, DefineAccountHandler>();
        services.AddScoped<ICommandHandler<DeactivateAccountCommand>, DeactivateAccountHandler>();
        services.AddScoped<ICommandHandler<SeedStandardChartCommand, SeedResult>, SeedStandardChartHandler>();
        services.AddScoped<IQueryHandler<ListAccountsQuery, Result<AccountPage>>, ListAccountsHandler>();

        services.AddScoped<ICommandHandler<PostJournalCommand, Guid>, PostJournalHandler>();
        services.AddScoped<IQueryHandler<GetJournalQuery, JournalView?>, GetJournalHandler>();
        services.AddScoped<IQueryHandler<ListJournalsQuery, Result<JournalPage>>, ListJournalsHandler>();
        services.AddScoped<ICommandHandler<RequestReversalCommand, Guid>, RequestReversalHandler>();
        services.AddScoped<ICommandHandler<DecideReversalCommand>, DecideReversalHandler>();
        services.AddScoped<IQueryHandler<ListReversalsQuery, Result<ReversalPage>>, ListReversalsHandler>();

        services.AddScoped<ICommandHandler<ProposeMappingCommand, Guid>, ProposeMappingHandler>();
        services.AddScoped<ICommandHandler<DecideMappingCommand>, DecideMappingHandler>();
        services.AddScoped<IQueryHandler<ListMappingProposalsQuery, Result<MappingProposalPage>>, ListMappingProposalsHandler>();
        services.AddScoped<IQueryHandler<ListActiveMappingsQuery, IReadOnlyList<MappingView>>, ListActiveMappingsHandler>();
        services.AddScoped<IQueryHandler<ListSourceKeysQuery, IReadOnlyList<SourceKeyInfo>>, ListSourceKeysHandler>();

        services.AddScoped<ICommandHandler<ReprocessSuspenseCommand, ReprocessSummary>, ReprocessSuspenseHandler>();
        services.AddScoped<IQueryHandler<ListSuspenseQuery, Result<SuspensePage>>, ListSuspenseHandler>();
        services.AddScoped<ICommandHandler<ApplyDefaultMappingsCommand, DefaultMappingsResult>, ApplyDefaultMappingsHandler>();
        services.AddScoped<ICommandHandler<ApproveDefaultMappingsCommand, ApproveDefaultsResult>, ApproveDefaultMappingsHandler>();
        services.AddScoped<ICommandHandler<ClosePeriodCommand, Guid>, ClosePeriodHandler>();
        services.AddScoped<ICommandHandler<RequestPeriodReopeningCommand, Guid>, RequestPeriodReopeningHandler>();
        services.AddScoped<ICommandHandler<DecidePeriodReopeningCommand>, DecidePeriodReopeningHandler>();
        services.AddScoped<IQueryHandler<ListReopeningsQuery, Result<ReopeningPage>>, ListReopeningsHandler>();
        services.AddScoped<IQueryHandler<ListPeriodsQuery, Result<PeriodPage>>, ListPeriodsHandler>();

        services.AddScoped<IQueryHandler<TrialBalanceQuery, Result<TrialBalance>>, TrialBalanceHandler>();
        services.AddScoped<IQueryHandler<BalanceSheetQuery, Result<BalanceSheet>>, BalanceSheetHandler>();
        services.AddScoped<IQueryHandler<IncomeStatementQuery, Result<IncomeStatement>>, IncomeStatementHandler>();
        return services;
    }

    public static Task MigrateAccountingDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<AccountingDbContext>().Database.MigrateAsync(ct);
    }

    /// <summary>Tüketici hem olay işleyicisi hem kaynak anahtarı sağlayıcısı olarak kaydedilir (anahtar kataloğu için).</summary>
    private static void AddConsumer<TEvent, TConsumer>(IServiceCollection services)
        where TEvent : IAuditableEvent
        where TConsumer : PostingConsumer<TEvent>
    {
        services.AddScoped<TConsumer>();
        services.AddScoped<IIntegrationEventHandler<TEvent>>(sp => sp.GetRequiredService<TConsumer>());
        services.AddScoped<IPostingSource>(sp => sp.GetRequiredService<TConsumer>());
    }
}
