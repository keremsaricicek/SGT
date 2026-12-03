using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Markers;

/// <summary>Marker isteği (Spec 018 KK1). RequestId istemcinin idempotency anahtarıdır. Note kişisel veya sağlık verisi içermez.</summary>
public sealed record RequestMarkerCommand(
    TenantId TenantId, Guid RequestId, Guid PlayerId, Guid ShiftId, string Currency, decimal Amount, DateOnly DueDate, string? Note, AuditContext Audit);

public sealed record DecideMarkerCommand(TenantId TenantId, Guid MarkerId, bool Approve, AuditContext Audit);

/// <summary>Geri ödeme (KK3). RepaymentId idempotency anahtarıdır; araç Cash veya Chips.</summary>
public sealed record RepayMarkerCommand(
    TenantId TenantId, Guid MarkerId, Guid RepaymentId, Guid ShiftId, Instrument Instrument, decimal Amount, AuditContext Audit);

/// <summary>Saklanan geri ödeme kaydından kurulur (Outstanding/Status ödeme anındaki değerdir); tekrar istekte yeniden hesaplama yoktur.</summary>
public sealed record MarkerRepaymentResult(Guid MarkerId, Guid RepaymentId, Guid TransactionId, string Instrument, decimal Amount, decimal Outstanding, string Status);

public sealed class RequestMarkerHandler(AccountSession session, IMarkerRepository markers, IShiftRepository shifts, IMarkerPolicyProvider policies, IClock clock)
    : ICommandHandler<RequestMarkerCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestMarkerCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await markers.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.PlayerId, command.ShiftId, command.Currency, command.Amount, command.DueDate, command.Note)
                ? existing.Id
                : FinanceErrors.DuplicateKeyMismatch;
        }

        var account = await session.Load(command.TenantId, command.PlayerId, valueGiving: true, ct);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var marker = Marker.Request(
            command.RequestId, account.Value, shift, command.Currency, command.Amount, command.DueDate, command.Note, clock.LocalToday(),
            await policies.Get(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (marker.IsFailure)
        {
            return marker.Error;
        }

        markers.Add(marker.Value);
        await session.Commit(ct);
        return marker.Value.Id;
    }
}

/// <summary>Müdür kararı (KK2). Onayda oyuncu kısıtı, tavan, vade ve çekmece yeniden okunur; red her zaman serbesttir.</summary>
public sealed class DecideMarkerHandler(AccountSession session, IMarkerRepository markers, IShiftRepository shifts, IMarkerPolicyProvider policies, IClock clock)
    : ICommandHandler<DecideMarkerCommand>
{
    public async Task<Result> Handle(DecideMarkerCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var marker = await markers.Get(command.TenantId, command.MarkerId, ct);
        if (marker is null)
        {
            return FinanceErrors.MarkerNotFound;
        }

        var account = await session.Load(command.TenantId, marker.PlayerId, valueGiving: command.Approve, ct);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var shift = command.Approve ? await shifts.Get(command.TenantId, marker.ShiftId, ct) : null;
        var decided = marker.Decide(account.Value, shift, command.Approve, clock.LocalToday(), await policies.Get(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided;
        }

        if (decided.Value is { } issue)
        {
            session.Add(issue);
        }

        await session.Commit(ct);
        return Result.Success();
    }
}

/// <summary>
/// Geri ödeme (KK3, KK4). Kısıtlı oyuncuda da serbesttir: borç kapatmak değer vermez. Tutar kalan borcu aşamaz.
/// </summary>
public sealed class RepayMarkerHandler(AccountSession session, IMarkerRepository markers, IShiftRepository shifts, IClock clock)
    : ICommandHandler<RepayMarkerCommand, MarkerRepaymentResult>
{
    public async Task<Result<MarkerRepaymentResult>> Handle(RepayMarkerCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var marker = await markers.Get(command.TenantId, command.MarkerId, ct);
        if (marker is null)
        {
            return FinanceErrors.MarkerNotFound;
        }

        var existing = marker.FindRepayment(command.RepaymentId);
        if (existing is not null)
        {
            return Marker.IsSameRepayment(existing, command.Instrument, command.Amount, command.ShiftId) ? Result(marker, existing) : FinanceErrors.DuplicateKeyMismatch;
        }

        if (await markers.RepaymentKeyUsed(command.TenantId, command.RepaymentId, ct))
        {
            return FinanceErrors.DuplicateKeyMismatch;
        }

        var account = await session.Load(command.TenantId, marker.PlayerId, valueGiving: false, ct);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var posted = marker.Repay(command.RepaymentId, account.Value, shift, command.Instrument, command.Amount, command.Audit, clock.UtcNow);
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        session.Add(posted.Value);
        await session.Commit(ct);
        return Result(marker, marker.FindRepayment(command.RepaymentId)!);
    }

    private static MarkerRepaymentResult Result(Marker marker, MarkerRepayment repayment) =>
        new(
            marker.Id, repayment.Id, repayment.TransactionId, repayment.Instrument.ToString(), repayment.Amount, repayment.OutstandingAfter,
            repayment.OutstandingAfter == 0m ? nameof(MarkerStatus.Settled) : nameof(MarkerStatus.Open));
}
