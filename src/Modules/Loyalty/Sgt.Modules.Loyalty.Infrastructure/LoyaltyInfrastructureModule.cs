using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Loyalty.Application.Adjustments;
using Sgt.Modules.Loyalty.Application.Comps;
using Sgt.Modules.Loyalty.Application.DirectComps;
using Sgt.Modules.Loyalty.Application.Earning;
using Sgt.Modules.Loyalty.Application.Promotions;
using Sgt.Modules.Loyalty.Application.Tournaments;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Application.Rules;
using Sgt.Modules.Loyalty.Application.Summary;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Loyalty.Infrastructure.Persistence;

namespace Sgt.Modules.Loyalty.Infrastructure;

public static class LoyaltyInfrastructureModule
{
    public static IServiceCollection AddLoyaltyModule(this IServiceCollection services, string connectionString)
    {
        services.AddPendingApprovalSource();
        services.AddDbContext<LoyaltyDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", LoyaltyDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<LoyaltyDbContext>("Loyalty");
        services.AddIntegrationEventType<LoyaltyChangedV1>();
        services.AddIntegrationEventType<PlayerRatedV1>();
        services.AddIntegrationEventType<Sgt.Modules.Slot.Contracts.SlotSessionEndedV1>();
        services.AddScoped<IIntegrationEventHandler<Sgt.Modules.Slot.Contracts.SlotSessionEndedV1>, SlotSessionEndedHandler>();
        services.AddIntegrationEventType<DirectCompChangedV1>();
        services.AddIntegrationEventType<CashCompGrantedV1>();
        services.AddIntegrationEventType<PromoCouponChangedV1>();
        services.AddIntegrationEventType<FreePlayRedeemedV1>();
        services.AddIntegrationEventType<TournamentChangedV1>();
        services.AddIntegrationEventType<TournamentEntryFeeCollectedV1>();
        services.AddIntegrationEventType<TournamentEntryFeeRefundedV1>();
        services.AddIntegrationEventType<TournamentPrizeAwardedV1>();

        services.AddScoped<ILoyaltyOutbox, LoyaltyOutbox>();
        services.AddSingleton<ICouponCodeGenerator, CouponCodeGenerator>();
        services.AddScoped<IPromotionRepository, PromotionRepository>();
        services.AddScoped<ITournamentRepository, TournamentRepository>();
        services.AddScoped<PromoEligibility>();
        services.AddScoped<ICommandHandler<DefinePromotionCommand, Guid>, DefinePromotionHandler>();
        services.AddScoped<ICommandHandler<SetPromotionActiveCommand>, SetPromotionActiveHandler>();
        services.AddScoped<ICommandHandler<DecidePromotionCommand>, DecidePromotionHandler>();
        services.AddScoped<ICommandHandler<IssueCouponCommand, IssuedCoupon>, IssueCouponHandler>();
        services.AddScoped<ICommandHandler<DecideCouponCommand>, DecideCouponHandler>();
        services.AddScoped<ICommandHandler<RedeemCouponCommand, RedeemedCoupon>, RedeemCouponHandler>();
        services.AddScoped<ICommandHandler<VoidCouponCommand>, VoidCouponHandler>();
        services.AddScoped<IQueryHandler<ListPromotionsQuery, IReadOnlyList<PromotionView>>, ListPromotionsHandler>();
        services.AddScoped<IQueryHandler<ListCouponsQuery, CouponPage>, ListCouponsHandler>();
        services.AddScoped<ICommandHandler<DefineTournamentCommand, Guid>, DefineTournamentHandler>();
        services.AddScoped<ICommandHandler<RegisterTournamentCommand, Guid>, RegisterTournamentHandler>();
        services.AddScoped<ICommandHandler<WithdrawTournamentCommand>, WithdrawTournamentHandler>();
        services.AddScoped<ICommandHandler<StartTournamentCommand>, StartTournamentHandler>();
        services.AddScoped<ICommandHandler<SetScoreCommand>, SetScoreHandler>();
        services.AddScoped<ICommandHandler<RequestFinishCommand>, RequestFinishHandler>();
        services.AddScoped<ICommandHandler<DecideFinishCommand>, DecideFinishHandler>();
        services.AddScoped<IQueryHandler<ListTournamentsQuery, IReadOnlyList<TournamentView>>, ListTournamentsHandler>();
        services.AddScoped<IQueryHandler<StandingsQuery, Result<IReadOnlyList<StandingView>>>, StandingsHandler>();

        services.AddScoped<TrackedLoyalty>();
        services.AddScoped<ILoyaltyAccountRepository, LoyaltyAccountRepository>();
        services.AddScoped<IApprovalRequestRepository, ApprovalRequestRepository>();
        services.AddScoped<ILoyaltyRuleStore, LoyaltyRuleStore>();
        services.AddScoped<IExpiryCandidates, ExpiryCandidates>();
        services.AddScoped<DirectCompRepository>();
        services.AddScoped<IDirectCompRepository>(p => p.GetRequiredService<DirectCompRepository>());
        services.AddScoped<IAdjustmentReader, AdjustmentReader>();
        services.AddScoped<IProposalReader, ProposalReader>();
        services.AddScoped<IQueryHandler<ListRuleProposalsQuery, Result<RuleProposalPage>>, ListRuleProposalsHandler>();
        services.AddScoped<IQueryHandler<ListCompPolicyProposalsQuery, Result<CompPolicyProposalPage>>, ListCompPolicyProposalsHandler>();
        services.AddScoped<IQueryHandler<ListPointsAdjustmentsQuery, Result<PointsAdjustmentPage>>, ListPointsAdjustmentsHandler>();
        services.AddScoped<IDirectCompReader>(p => p.GetRequiredService<DirectCompRepository>());
        services.AddScoped<ICompPolicyStore, CompPolicyStore>();
        services.AddScoped<GiverDayTotals>();
        services.AddScoped<CompContextReader>();
        services.AddScoped<CompRateProvider>();
        services.AddScoped<ILoyaltyInbox, LoyaltyInbox>();
        services.AddScoped<ILoyaltyUnitOfWork, LoyaltyUnitOfWork>();
        services.AddScoped<IPlayerTierQuery, PlayerTierQuery>();
        services.AddScoped<IDailyLoyaltyQuery, DailyLoyaltyQuery>();
        services.AddScoped<IPlayerLoyaltyReportQuery, PlayerLoyaltyReportQuery>();
        services.AddScoped<IPlayerCompQuery, PlayerCompQuery>();

        services.AddScoped<IIntegrationEventHandler<PlayerRatedV1>, PlayerRatedHandler>();
        services.AddScoped<ICommandHandler<RequestCompCommand, Guid>, RequestCompHandler>();
        services.AddScoped<ICommandHandler<DecideCompCommand>, DecideCompHandler>();
        services.AddScoped<ICommandHandler<RequestPointsAdjustmentCommand, Guid>, RequestPointsAdjustmentHandler>();
        services.AddScoped<ICommandHandler<DecidePointsAdjustmentCommand>, DecidePointsAdjustmentHandler>();
        services.AddScoped<ICommandHandler<ProposeLoyaltyRulesCommand, Guid>, ProposeLoyaltyRulesHandler>();
        services.AddScoped<ICommandHandler<DecideLoyaltyRulesCommand>, DecideLoyaltyRulesHandler>();
        services.AddScoped<ICommandHandler<ExpirePointsCommand, ExpiryResult>, ExpirePointsHandler>();
        services.AddScoped<IQueryHandler<GetLoyaltyRulesQuery, LoyaltyRulesView>, GetLoyaltyRulesHandler>();
        services.AddScoped<ICommandHandler<GiveDirectCompCommand, Guid>, GiveDirectCompHandler>();
        services.AddScoped<ICommandHandler<DecideDirectCompCommand>, DecideDirectCompHandler>();
        services.AddScoped<ICommandHandler<ProposeCompPolicyCommand, Guid>, ProposeCompPolicyHandler>();
        services.AddScoped<ICommandHandler<DecideCompPolicyCommand>, DecideCompPolicyHandler>();
        services.AddScoped<IQueryHandler<ListDirectCompsQuery, DirectCompPage>, ListDirectCompsHandler>();
        services.AddScoped<IQueryHandler<GetCompPolicyQuery, CompPolicyView>, GetCompPolicyHandler>();
        services.AddScoped<IQueryHandler<GetLoyaltySummaryQuery, LoyaltySummary>, GetLoyaltySummaryHandler>();
        return services;
    }

    public static Task MigrateLoyaltyDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<LoyaltyDbContext>().Database.MigrateAsync(ct);
    }
}
