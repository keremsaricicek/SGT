using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Treasury;

/// <summary>
/// Ana kasa işlemi kararı. AllowedKinds: uç noktanın yetki ailesi (dış işlem, devir, sayım); işlem türü bu aileden değilse bulunamadı sayılır.
/// </summary>
public sealed record DecideVaultOperationCommand(
    TenantId TenantId, Guid OperationId, bool Approve, IReadOnlyCollection<VaultOperationKind> AllowedKinds, AuditContext Audit);

public sealed class DecideVaultOperationHandler(
    IVaultRepository vaults, IShiftRepository shifts, IVaultPolicyProvider policies, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideVaultOperationCommand>
{
    public async Task<Result> Handle(DecideVaultOperationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var operation = await vaults.GetOperation(command.TenantId, command.OperationId, ct);
        if (operation is null || !command.AllowedKinds.Contains(operation.Kind))
        {
            return FinanceErrors.VaultOperationNotFound;
        }

        CashierShift? shift = null;
        if (operation.ShiftId is { } shiftId)
        {
            shift = await shifts.Get(command.TenantId, shiftId, ct);
            if (shift is null)
            {
                return FinanceErrors.ShiftNotFound;
            }
        }

        var vault = await vaults.GetVault(command.TenantId, ct);
        var policy = await policies.Get(command.TenantId, ct);
        var result = operation.Decide(vault, shift, command.Approve, policy, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
