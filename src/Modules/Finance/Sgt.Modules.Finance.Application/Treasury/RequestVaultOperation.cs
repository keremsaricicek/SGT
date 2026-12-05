using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Treasury;

/// <summary>
/// Ana kasa işlemi isteği (Spec 015 KK1, Spec 016 KK1). RequestId istemcinin idempotency anahtarıdır.
/// Not serbest metindir: kişisel veya sağlık verisi yazılmaz.
/// </summary>
public sealed record RequestVaultOperationCommand(
    TenantId TenantId, Guid RequestId, VaultOperationKind Kind, Guid? ShiftId, IReadOnlyList<DrawerAmount> Lines, string? Note, AuditContext Audit);

public sealed class RequestVaultOperationHandler(
    IVaultRepository vaults, IShiftRepository shifts, IVaultPolicyProvider policies, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestVaultOperationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestVaultOperationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var policy = await policies.Get(command.TenantId, ct);
        var existing = await vaults.GetOperation(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.Kind, command.ShiftId, command.Lines, command.Note, policy)
                ? existing.Id
                : FinanceErrors.DuplicateKeyMismatch;
        }

        CashierShift? shift = null;
        if (command.ShiftId is { } shiftId)
        {
            shift = await shifts.Get(command.TenantId, shiftId, ct);
            if (shift is null)
            {
                return FinanceErrors.ShiftNotFound;
            }
        }

        var vault = await vaults.GetVault(command.TenantId, ct);
        var operation = VaultOperation.Request(
            command.RequestId, vault, shift, command.Kind, command.Lines, command.Note, policy, command.Audit, clock.UtcNow);
        if (operation.IsFailure)
        {
            return operation.Error;
        }

        vaults.Add(operation.Value);
        await unitOfWork.Commit(ct);
        return operation.Value.Id;
    }
}
