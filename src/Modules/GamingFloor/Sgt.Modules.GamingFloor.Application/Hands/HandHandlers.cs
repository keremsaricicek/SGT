using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Devices;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Hands;

/// <summary>Kayıt sonucu; tekrar istekte saklanan değerler döner (idempotency).</summary>
public sealed record HandRecordedView(Guid EntryId, int HandCount, decimal ChipsInFront, decimal TotalBet);

public sealed record RecordHandCommand(TenantId TenantId, Guid RatingId, Guid RequestId, decimal Bet, decimal ChipDelta, AuditContext Audit, string? DeviceKey = null);

/// <summary>Inspector el sonu: koltuk (rating) seç, chip değişimi gir, kaydet (Spec 027 KK2–KK5).</summary>
public sealed class RecordHandHandler(DeviceGate gate, ITableRepository tables, IRatingRepository ratings, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordHandCommand, HandRecordedView>
{
    public Task<Result<HandRecordedView>> Handle(RecordHandCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChipEntries.Record(
            gate, tables, ratings, unitOfWork, clock, command.TenantId, command.RatingId, command.RequestId, ChipEntryKind.Hand,
            command.Bet, command.ChipDelta, command.Audit, command.DeviceKey, (rating, table, at) => rating.RecordHand(table, command.RequestId, command.Bet, command.ChipDelta, command.Audit, at), ct);
    }
}

public sealed record RecordChipAdjustmentCommand(TenantId TenantId, Guid RatingId, Guid RequestId, decimal ChipDelta, AuditContext Audit, string? DeviceKey = null);

/// <summary>Oyuncu masaya chip getirdi/çekti (Spec 027 KK4).</summary>
public sealed class RecordChipAdjustmentHandler(DeviceGate gate, ITableRepository tables, IRatingRepository ratings, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordChipAdjustmentCommand, HandRecordedView>
{
    public Task<Result<HandRecordedView>> Handle(RecordChipAdjustmentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChipEntries.Record(
            gate, tables, ratings, unitOfWork, clock, command.TenantId, command.RatingId, command.RequestId, ChipEntryKind.Adjustment,
            0m, command.ChipDelta, command.Audit, command.DeviceKey, (rating, _, at) => rating.AdjustChips(command.RequestId, command.ChipDelta, command.Audit, at), ct);
    }
}

public sealed record FinishRatingFromHandsCommand(TenantId TenantId, Guid RatingId, AuditContext Audit, string? DeviceKey = null);

/// <summary>Rating'i el kayıtlarından bitirir: ortalama bahis, sonuç ve süre sistemce hesaplanır (Spec 027 KK6). Kayıtlı cihazdan, cihaz sırrıyla (DeviceGate).</summary>
public sealed class FinishRatingFromHandsHandler(DeviceGate gate, ITableRepository tables, IRatingRepository ratings, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<FinishRatingFromHandsCommand>
{
    public async Task<Result> Handle(FinishRatingFromHandsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var device = await gate.Ensure(command.TenantId, command.Audit, command.DeviceKey, ct);
        if (device.IsFailure)
        {
            return device.Error;
        }

        var rating = await ratings.Get(command.TenantId, command.RatingId, ct);
        var table = rating is null ? null : await tables.Get(command.TenantId, rating.TableId, ct);
        if (rating is null || table is null)
        {
            return FloorErrors.RatingNotFound;
        }

        var result = rating.FinishFromHands(table, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>El sonu ve düzeltme için ortak akış: cihaz → idempotency → aggregate → commit.</summary>
internal static class ChipEntries
{
    public static async Task<Result<HandRecordedView>> Record(
        DeviceGate gate, ITableRepository tables, IRatingRepository ratings, IFloorUnitOfWork unitOfWork, IClock clock,
        TenantId tenantId, Guid ratingId, Guid requestId, ChipEntryKind kind, decimal bet, decimal chipDelta, AuditContext audit, string? deviceKey,
        Func<Rating, GamingTable, DateTimeOffset, Result<ChipEntry>> apply, CancellationToken ct)
    {
        var device = await gate.Ensure(tenantId, audit, deviceKey, ct);
        if (device.IsFailure)
        {
            return device.Error;
        }

        if (await ratings.FindEntry(tenantId, requestId, ct) is { } existing)
        {
            return existing.SameContentAs(ratingId, kind, bet, chipDelta) ? ViewOf(existing) : FloorErrors.DuplicateRequestMismatch;
        }

        var rating = await ratings.Get(tenantId, ratingId, ct);
        var table = rating is null ? null : await tables.Get(tenantId, rating.TableId, ct);
        if (rating is null || table is null)
        {
            return FloorErrors.RatingNotFound;
        }

        var entry = apply(rating, table, clock.UtcNow);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        await unitOfWork.Commit(ct);
        return ViewOf(entry.Value);
    }

    private static HandRecordedView ViewOf(ChipEntry e) => new(e.Id, e.HandNumber, e.ChipsAfter, e.TotalBetAfter);
}
