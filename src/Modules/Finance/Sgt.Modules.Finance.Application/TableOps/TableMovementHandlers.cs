using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.TableOps;

/// <summary>
/// Masa fill (ana kasa → masa) veya credit (masa → ana kasa) isteği (Spec 055). RequestId istemcinin idempotency anahtarıdır.
/// Not serbest metindir: kişisel veya sağlık verisi yazılmaz.
/// </summary>
public sealed record RequestTableMovementCommand(
    TenantId TenantId, Guid RequestId, VaultOperationKind Kind, string TableCode, IReadOnlyList<DrawerAmount> Lines, string? Note, AuditContext Audit);

public sealed class RequestTableMovementHandler(
    IVaultRepository vaults, ITableLookup tables, IVaultPolicyProvider policies, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestTableMovementCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestTableMovementCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var code = VaultOperation.NormalizeCode(command.TableCode);
        var existing = await vaults.GetOperation(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameTableRequest(command.Kind, code, null, null, command.Lines, [], command.Note) ? existing.Id : FinanceErrors.DuplicateKeyMismatch;
        }

        var table = await tables.Get(command.TenantId, code, ct);
        if (table is null)
        {
            return FinanceErrors.TableNotFound;
        }

        var operation = VaultOperation.RequestTableMovement(
            command.RequestId, await vaults.GetVault(command.TenantId, ct), command.Kind, table, command.Lines, command.Note,
            await policies.Get(command.TenantId, ct), command.Audit, clock.UtcNow);
        if (operation.IsFailure)
        {
            return operation.Error;
        }

        vaults.Add(operation.Value);
        await unitOfWork.Commit(ct);
        return operation.Value.Id;
    }
}

/// <summary>Masa işlemi kararı (fill, credit, drop, drop düzeltmesi). AllowedKinds: uç noktanın yetki ailesi; işlem bu aileden değilse bulunamadı sayılır.</summary>
public sealed record DecideTableOperationCommand(
    TenantId TenantId, Guid OperationId, bool Approve, IReadOnlyCollection<VaultOperationKind> AllowedKinds, AuditContext Audit);

public sealed class DecideTableOperationHandler(
    IVaultRepository vaults, ITableLookup tables, IVaultPolicyProvider policies, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideTableOperationCommand>
{
    public async Task<Result> Handle(DecideTableOperationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var operation = await vaults.GetOperation(command.TenantId, command.OperationId, ct);
        if (operation is null || !operation.IsTableOperation || !command.AllowedKinds.Contains(operation.Kind))
        {
            return FinanceErrors.VaultOperationNotFound;
        }

        // Fill/credit onayında masa durumu ve defter stoğu yeniden okunur (dört göz onayda da denetler).
        var table = operation.Kind is VaultOperationKind.TableFill or VaultOperationKind.TableCredit && command.Approve
            ? await tables.Get(command.TenantId, operation.Table!.TableCode, ct)
            : null;
        var result = operation.Decide(
            await vaults.GetVault(command.TenantId, ct), null, command.Approve, await policies.Get(command.TenantId, ct), command.Audit, clock.UtcNow, table);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
