using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Chart;

public sealed record DefineAccountCommand(TenantId TenantId, string Code, string Name, AccountKind Kind, AuditContext Audit);

public sealed record DeactivateAccountCommand(TenantId TenantId, string Code, AuditContext Audit);

public sealed record SeedStandardChartCommand(TenantId TenantId, AuditContext Audit);

public sealed record SeedResult(int Added, int AlreadyPresent);

public sealed record ListAccountsQuery(TenantId TenantId, string? Cursor, bool ActiveOnly, int Limit);

public sealed class DefineAccountHandler(IAccountRepository accounts, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DefineAccountCommand>
{
    public async Task<Result> Handle(DefineAccountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var code = command.Code?.Trim() ?? string.Empty;
        if (await accounts.Get(command.TenantId, code, ct) is not null)
        {
            return AccountingErrors.AccountExists;
        }

        var parent = Account.ParentOf(code.Length == 0 ? "x" : code) is { } parentCode ? await accounts.Get(command.TenantId, parentCode, ct) : null;
        var at = clock.UtcNow;
        var account = Account.Define(command.TenantId, code, command.Name, command.Kind, parent, command.Audit, at);
        if (account.IsFailure)
        {
            return account.Error;
        }

        accounts.Add(account.Value);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, at, Guid.Empty, "AccountDefined", $"{account.Value.Code} {account.Value.Kind}"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class DeactivateAccountHandler(IAccountRepository accounts, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DeactivateAccountCommand>
{
    public async Task<Result> Handle(DeactivateAccountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var account = await accounts.Get(command.TenantId, command.Code?.Trim() ?? string.Empty, ct);
        if (account is null)
        {
            return AccountingErrors.AccountNotFound;
        }

        if (!account.IsActive)
        {
            return Result.Success();
        }

        account.Deactivate();
        accounts.SaveDeactivation(account);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, clock.UtcNow, Guid.Empty, "AccountDeactivated", account.Code));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Standart tek düzen ana hesaplarını yükler; var olan hesaba dokunmaz (tekrar çalıştırma etkisiz).</summary>
public sealed class SeedStandardChartHandler(IAccountRepository accounts, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock) : ICommandHandler<SeedStandardChartCommand, SeedResult>
{
    public async Task<Result<SeedResult>> Handle(SeedStandardChartCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await accounts.ExistingCodes(command.TenantId, StandardChart.Accounts.Select(a => a.Code).ToList(), ct);
        var at = clock.UtcNow;
        var added = 0;
        foreach (var standard in StandardChart.Accounts.Where(a => !existing.Contains(a.Code)))
        {
            var account = Account.Define(command.TenantId, standard.Code, standard.Name, standard.Kind, null, command.Audit, at);
            if (account.IsFailure)
            {
                return account.Error;
            }

            accounts.Add(account.Value);
            added++;
        }

        if (added > 0)
        {
            outbox.Add(Changes.Of(command.TenantId, command.Audit, at, Guid.Empty, "AccountDefined", $"Standart hesap planı: {added} hesap"));
            await unitOfWork.Commit(ct);
        }

        return new SeedResult(added, existing.Count);
    }
}

public sealed class ListAccountsHandler(IAccountRepository accounts) : IQueryHandler<ListAccountsQuery, Result<AccountPage>>
{
    public async Task<Result<AccountPage>> Handle(ListAccountsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var limit = Cursors.Limit(query.Limit);
        var rows = await accounts.List(query.TenantId, new AccountPageRequest(string.IsNullOrEmpty(query.Cursor) ? null : query.Cursor, query.ActiveOnly, limit + 1), ct);
        var items = rows.Take(limit).Select(a => new AccountView(a.Code, a.Name, a.Kind.ToString(), a.ParentCode, a.IsActive)).ToList();
        return new AccountPage(items, rows.Count > limit ? items[^1].Code : null);
    }
}
