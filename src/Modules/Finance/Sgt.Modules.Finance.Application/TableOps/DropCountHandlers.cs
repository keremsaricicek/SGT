using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.TableOps;

/// <summary>Sayım oturumu açar (Spec 056). SessionId istemcinin idempotency anahtarıdır; aynı anda tek açık oturum olur.</summary>
public sealed record OpenDropSessionCommand(TenantId TenantId, Guid SessionId, AuditContext Audit);

public sealed class OpenDropSessionHandler(IDropSessionRepository sessions, IFinanceUnitOfWork unitOfWork, IClock clock) : ICommandHandler<OpenDropSessionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(OpenDropSessionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var today = clock.LocalToday();
        var existing = await sessions.Get(command.TenantId, command.SessionId, ct);
        if (existing is not null)
        {
            return existing.IsSameOpen(today) ? existing.Id : FinanceErrors.DuplicateKeyMismatch;
        }

        if (await sessions.GetOpen(command.TenantId, ct) is not null)
        {
            return FinanceErrors.DropSessionAlreadyOpen;
        }

        sessions.Add(DropCountSession.Open(command.SessionId, command.TenantId, today, command.Audit, clock.UtcNow));
        await unitOfWork.Commit(ct);
        return command.SessionId;
    }
}

public sealed record CloseDropSessionCommand(TenantId TenantId, Guid SessionId, AuditContext Audit);

/// <summary>Sayım oturumunu kapatır; onay bekleyen giriş varken kapanmaz. Kapalı oturuma tekrar kapama çakışmadır.</summary>
public sealed class CloseDropSessionHandler(IDropSessionRepository sessions, ITableOpsQuery query, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CloseDropSessionCommand>
{
    public async Task<Result> Handle(CloseDropSessionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        await sessions.Lock(command.TenantId, command.SessionId, ct);
        var session = await sessions.Get(command.TenantId, command.SessionId, ct);
        if (session is null)
        {
            return FinanceErrors.DropSessionNotFound;
        }

        var closed = session.Close(await query.PendingDropEntries(command.TenantId, session.Id, ct), command.Audit, clock.UtcNow);
        if (closed.IsFailure)
        {
            return closed;
        }

        await sessions.MarkClosed(session, ct);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Masa drop sayımı girişi. Counted sayılan nakit, Expected pit'in bildirdiği beklenen nakit (aynı para birimleri).</summary>
public sealed record RequestDropCountCommand(
    TenantId TenantId, Guid RequestId, Guid SessionId, string TableCode, IReadOnlyList<DrawerAmount> Counted, IReadOnlyList<DrawerAmount> Expected, string? Note, AuditContext Audit);

public sealed class RequestDropCountHandler(
    IVaultRepository vaults, IDropSessionRepository sessions, ITableLookup tables, ITableOpsQuery query, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestDropCountCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestDropCountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var code = VaultOperation.NormalizeCode(command.TableCode);
        await sessions.Lock(command.TenantId, command.SessionId, ct);
        var existing = await vaults.GetOperation(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameTableRequest(VaultOperationKind.TableDrop, code, command.SessionId, null, command.Counted, command.Expected, command.Note)
                ? existing.Id
                : FinanceErrors.DuplicateKeyMismatch;
        }

        var session = await sessions.Get(command.TenantId, command.SessionId, ct);
        if (session is null)
        {
            return FinanceErrors.DropSessionNotFound;
        }

        if (!session.IsOpen)
        {
            return FinanceErrors.DropSessionClosed;
        }

        if (!await tables.Exists(command.TenantId, code, ct))
        {
            return FinanceErrors.TableNotFound;
        }

        if (await query.DropCounted(command.TenantId, session.Id, code, ct))
        {
            return FinanceErrors.DropAlreadyCounted;
        }

        var operation = VaultOperation.RequestDropCount(
            command.RequestId, await vaults.GetVault(command.TenantId, ct), session.Id, code, command.Counted, command.Expected, command.Note, command.Audit, clock.UtcNow);
        if (operation.IsFailure)
        {
            return operation.Error;
        }

        vaults.Add(operation.Value);
        await unitOfWork.Commit(ct);
        return operation.Value.Id;
    }
}

/// <summary>Onaylı drop sayımının dört gözlü, tek seferlik ters kaydı (Spec 056 KK6).</summary>
public sealed record RequestDropCorrectionCommand(TenantId TenantId, Guid RequestId, Guid OriginalId, string? Note, AuditContext Audit);

public sealed class RequestDropCorrectionHandler(IVaultRepository vaults, ITableOpsQuery query, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestDropCorrectionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestDropCorrectionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var original = await vaults.GetOperation(command.TenantId, command.OriginalId, ct);
        if (original is null || original.Kind != VaultOperationKind.TableDrop)
        {
            return FinanceErrors.VaultOperationNotFound;
        }

        var existing = await vaults.GetOperation(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameTableRequest(VaultOperationKind.TableDropCorrection, original.Table!.TableCode, original.Table.DropSessionId, original.Id, original.Lines, [], command.Note)
                ? existing.Id
                : FinanceErrors.DuplicateKeyMismatch;
        }

        if (await query.CorrectionExists(command.TenantId, original.Id, ct))
        {
            return FinanceErrors.DropAlreadyCorrected;
        }

        var operation = VaultOperation.RequestDropCorrection(command.RequestId, await vaults.GetVault(command.TenantId, ct), original, command.Note, command.Audit, clock.UtcNow);
        if (operation.IsFailure)
        {
            return operation.Error;
        }

        vaults.Add(operation.Value);
        await unitOfWork.Commit(ct);
        return operation.Value.Id;
    }
}
