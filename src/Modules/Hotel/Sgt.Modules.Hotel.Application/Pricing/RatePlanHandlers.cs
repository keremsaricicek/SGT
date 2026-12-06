using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Pricing;

/// <summary>
/// Konaklama fiyatı (Spec 059): fiyat planı verilmişse plandan (sezon fiyatı + kısıtlar), verilmemişse oda tipi taban fiyatından (kısıtsız).
/// Rezervasyon sonucu anlık görüntü olarak saklar; sonradan plan değişse rezervasyon fiyatı değişmez.
/// </summary>
public sealed class StayPricer(IRatePlanRepository plans)
{
    /// <summary>Plan yoksa (planId null) null döner: çağıran oda tipi taban fiyatını kullanır.</summary>
    public async Task<Result<StayQuote?>> Quote(TenantId tenantId, RoomType type, Guid? ratePlanId, DateOnly arrival, DateOnly departure, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (ratePlanId is not { } planId)
        {
            return Result.Success<StayQuote?>(null);
        }

        var plan = await plans.Get(tenantId, planId, ct);
        if (plan is null)
        {
            return HotelErrors.RatePlanNotFound;
        }

        var quote = plan.Quote(type.Id, arrival, departure);
        if (quote.IsFailure)
        {
            return quote.Error;
        }

        return Result.Success<StayQuote?>(quote.Value);
    }
}

/// <summary>RatePlanId istemci idempotency anahtarıdır. Taban fiyat KDV dahil (brüt) gecelik tutar; para birimi oda tipininkidir.</summary>
public sealed record DefineRatePlanCommand(TenantId TenantId, Guid RatePlanId, Guid RoomTypeId, string Code, string Name, decimal BaseRate, int MinNights, AuditContext Audit);

public sealed class DefineRatePlanHandler(IRatePlanRepository plans, IRoomTypeRepository types, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DefineRatePlanCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineRatePlanCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await plans.Get(command.TenantId, command.RatePlanId, ct) is { } existing)
        {
            return existing.Matches(command.RoomTypeId, command.Code, command.Name, command.BaseRate, command.MinNights) ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        var type = await types.Get(command.TenantId, command.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        var plan = RatePlan.Define(command.RatePlanId, command.TenantId, type, command.Code, command.Name, command.BaseRate, command.MinNights, command.Audit, clock.UtcNow);
        if (plan.IsFailure)
        {
            return plan.Error;
        }

        if (await plans.CodeExists(command.TenantId, plan.Value.Code, ct))
        {
            return HotelErrors.CodeTaken;
        }

        plans.Add(plan.Value);
        await unitOfWork.Commit(ct);
        return plan.Value.Id;
    }
}

/// <summary>SeasonId istemci idempotency anahtarıdır. Aralık [From, To): son gün hariç.</summary>
public sealed record AddRateSeasonCommand(
    TenantId TenantId, Guid RatePlanId, Guid SeasonId, DateOnly From, DateOnly To, decimal Rate, int MinNights, bool ClosedToArrival, bool ClosedToDeparture, AuditContext Audit);

public sealed class AddRateSeasonHandler(IRatePlanRepository plans, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<AddRateSeasonCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AddRateSeasonCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await plans.Get(command.TenantId, command.RatePlanId, ct);
        if (plan is null)
        {
            return HotelErrors.RatePlanNotFound;
        }

        if (plan.FindSeason(command.SeasonId) is { } existing)
        {
            return existing.From == command.From && existing.To == command.To && existing.Rate == command.Rate && existing.MinNights == command.MinNights
                && existing.ClosedToArrival == command.ClosedToArrival && existing.ClosedToDeparture == command.ClosedToDeparture
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var result = plan.AddSeason(command.SeasonId, command.From, command.To, command.Rate, command.MinNights, command.ClosedToArrival, command.ClosedToDeparture, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.Commit(ct);
        return command.SeasonId;
    }
}

public sealed record SetRatePlanActiveCommand(TenantId TenantId, Guid RatePlanId, bool Active, AuditContext Audit);

public sealed class SetRatePlanActiveHandler(IRatePlanRepository plans, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<SetRatePlanActiveCommand>
{
    public async Task<Result> Handle(SetRatePlanActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await plans.Get(command.TenantId, command.RatePlanId, ct);
        if (plan is null)
        {
            return HotelErrors.RatePlanNotFound;
        }

        if (command.Active)
        {
            plan.Activate(command.Audit, clock.UtcNow);
        }
        else
        {
            plan.Deactivate(command.Audit, clock.UtcNow);
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record RateSeasonView(Guid Id, DateOnly From, DateOnly To, decimal Rate, int MinNights, bool ClosedToArrival, bool ClosedToDeparture);

public sealed record RatePlanView(
    Guid Id, Guid RoomTypeId, string Code, string Name, string Currency, decimal BaseRate, int MinNights, bool Active, IReadOnlyList<RateSeasonView> Seasons);

public sealed record ListRatePlansQuery(TenantId TenantId, Guid? RoomTypeId);

public sealed class ListRatePlansHandler(IRatePlanRepository plans) : IQueryHandler<ListRatePlansQuery, IReadOnlyList<RatePlanView>>
{
    public async Task<IReadOnlyList<RatePlanView>> Handle(ListRatePlansQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await plans.List(query.TenantId, query.RoomTypeId, ct)).Select(p => new RatePlanView(
            p.Id, p.RoomTypeId, p.Code, p.Name, p.Currency, p.BaseRate.Amount, p.MinNights, p.Active,
            p.Seasons.OrderBy(s => s.From).Select(s => new RateSeasonView(s.Id, s.From, s.To, s.Rate, s.MinNights, s.ClosedToArrival, s.ClosedToDeparture)).ToList())).ToList();
    }
}

public sealed record QuoteStayQuery(TenantId TenantId, Guid RoomTypeId, Guid? RatePlanId, DateOnly Arrival, DateOnly Departure);

public sealed record NightRateView(DateOnly Night, decimal Amount);

public sealed record StayQuoteView(Guid? RatePlanId, string Currency, IReadOnlyList<NightRateView> Nights, decimal Total);

/// <summary>Rezervasyon öncesi fiyat teklifi (ekranda gösterim): kayıt oluşturmaz; kısıt ihlali hata olarak döner.</summary>
public sealed class QuoteStayHandler(IRoomTypeRepository types, StayPricer pricer) : IQueryHandler<QuoteStayQuery, Result<StayQuoteView>>
{
    public async Task<Result<StayQuoteView>> Handle(QuoteStayQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var type = await types.Get(query.TenantId, query.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        if (!Availability.IsValidRange(query.Arrival, query.Departure, Reservation.MaxNights))
        {
            return HotelErrors.InvalidStay;
        }

        var quote = await pricer.Quote(query.TenantId, type, query.RatePlanId, query.Arrival, query.Departure, ct);
        if (quote.IsFailure)
        {
            return quote.Error;
        }

        var q = quote.Value ?? new StayQuote(null, type.NightlyRate.Currency,
            Enumerable.Range(query.Arrival.DayNumber, query.Departure.DayNumber - query.Arrival.DayNumber).Select(d => new NightRate(DateOnly.FromDayNumber(d), type.NightlyRate.Amount)).ToList());
        return new StayQuoteView(q.RatePlanId, q.Currency, q.Nights.Select(n => new NightRateView(n.Night, n.Amount)).ToList(), q.Total);
    }
}
