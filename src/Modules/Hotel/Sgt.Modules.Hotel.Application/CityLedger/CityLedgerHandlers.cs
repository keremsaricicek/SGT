using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.CityLedger;

/// <summary>AccountId istemci idempotency anahtarıdır. Name şirket unvanıdır (gerçek kişi adı/kişisel veri yazılmaz).</summary>
public sealed record DefineCityLedgerAccountCommand(TenantId TenantId, Guid AccountId, string Code, string Name, string Currency, AuditContext Audit);

public sealed class DefineCityLedgerAccountHandler(ICityLedgerRepository accounts, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DefineCityLedgerAccountCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineCityLedgerAccountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await accounts.Get(command.TenantId, command.AccountId, ct) is { } existing)
        {
            return string.Equals(existing.Code, (command.Code ?? string.Empty).Trim(), StringComparison.Ordinal) && existing.Name == (command.Name ?? string.Empty).Trim()
                && string.Equals(existing.Currency, (command.Currency ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var account = CityLedgerAccount.Define(command.AccountId, command.TenantId, command.Code, command.Name, command.Currency, command.Audit, clock.UtcNow);
        if (account.IsFailure)
        {
            return account.Error;
        }

        if (await accounts.CodeExists(command.TenantId, account.Value.Code, ct))
        {
            return HotelErrors.CodeTaken;
        }

        accounts.Add(account.Value);
        await unitOfWork.Commit(ct);
        return account.Value.Id;
    }
}

/// <summary>EntryId istemci idempotency anahtarıdır (folio CityLedger satırı ve cari hesap satırı aynı kimliği taşır).</summary>
public sealed record TransferFolioToCityLedgerCommand(TenantId TenantId, Guid FolioId, Guid AccountId, Guid EntryId, AuditContext Audit);

/// <summary>
/// Folio bakiyesini cari hesaba aktarır (Spec 062): folioda bakiye tutarında CityLedger satırı, hesapta aynı tutarda borç satırı; tek işlemde.
/// Kasa hareketi üretilmez; muhasebe olayı HotelCityLedgerChangedV1 ile gider.
/// </summary>
public sealed class TransferFolioToCityLedgerHandler(IFolioRepository folios, ICityLedgerRepository accounts, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<TransferFolioToCityLedgerCommand, decimal>
{
    public async Task<Result<decimal>> Handle(TransferFolioToCityLedgerCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var folio = await folios.Get(command.TenantId, command.FolioId, ct);
        if (folio is null)
        {
            return HotelErrors.FolioNotFound;
        }

        var account = await accounts.Get(command.TenantId, command.AccountId, ct);
        if (account is null)
        {
            return HotelErrors.CityLedgerNotFound;
        }

        if (folio.FindEntry(command.EntryId) is { } existing)
        {
            return existing.Kind == FolioEntryKind.CityLedger && account.FindEntry(command.EntryId) is { } done && done.FolioId == folio.Id
                ? existing.Amount.Amount
                : HotelErrors.DuplicateRequestMismatch;
        }

        if (folio.Currency != account.Currency)
        {
            return HotelErrors.CityLedgerCurrencyMismatch;
        }

        var now = clock.UtcNow;
        var entry = folio.TransferToCityLedger(command.EntryId, command.Audit, now);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        var received = account.ReceiveTransfer(command.EntryId, folio.Id, entry.Value.Amount, command.Audit, now);
        if (received.IsFailure)
        {
            return received.Error;
        }

        await unitOfWork.Commit(ct);
        return entry.Value.Amount.Amount;
    }
}

/// <summary>EntryId istemci idempotency anahtarıdır. Method: Card veya BankTransfer.</summary>
public sealed record SettleCityLedgerCommand(TenantId TenantId, Guid AccountId, Guid EntryId, string Method, decimal Amount, AuditContext Audit);

public sealed class SettleCityLedgerHandler(ICityLedgerRepository accounts, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<SettleCityLedgerCommand, decimal>
{
    public async Task<Result<decimal>> Handle(SettleCityLedgerCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var account = await accounts.Get(command.TenantId, command.AccountId, ct);
        if (account is null)
        {
            return HotelErrors.CityLedgerNotFound;
        }

        if (account.FindEntry(command.EntryId) is { } existing)
        {
            return existing.Kind == CityLedgerEntryKind.Settlement && existing.Method == command.Method && existing.Amount.Amount == command.Amount
                ? account.Balance
                : HotelErrors.DuplicateRequestMismatch;
        }

        var entry = account.Settle(command.EntryId, command.Method, Money.Of(command.Amount, account.Currency), command.Audit, clock.UtcNow);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        await unitOfWork.Commit(ct);
        return account.Balance;
    }
}

public sealed record ListCityLedgerQuery(TenantId TenantId);

public sealed record CityLedgerAccountView(Guid Id, string Code, string Name, string Currency, decimal Balance);

public sealed class ListCityLedgerHandler(ICityLedgerRepository accounts) : IQueryHandler<ListCityLedgerQuery, IReadOnlyList<CityLedgerAccountView>>
{
    public async Task<IReadOnlyList<CityLedgerAccountView>> Handle(ListCityLedgerQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await accounts.ListWithBalance(query.TenantId, ct)).Select(a => new CityLedgerAccountView(a.Id, a.Code, a.Name, a.Currency, a.Balance)).ToList();
    }
}

public sealed record GetCityLedgerQuery(TenantId TenantId, Guid AccountId);

public sealed record CityLedgerEntryView(Guid Id, string Direction, string Kind, decimal Amount, Guid? FolioId, string? Method, DateTimeOffset At);

/// <summary>Son 200 satır; bakiye tüm defterden SQL toplamıdır.</summary>
public sealed record CityLedgerDetailView(Guid Id, string Code, string Name, string Currency, decimal Balance, IReadOnlyList<CityLedgerEntryView> Entries);

public sealed class GetCityLedgerHandler(ICityLedgerRepository accounts) : IQueryHandler<GetCityLedgerQuery, CityLedgerDetailView?>
{
    public const int RecentLimit = 200;

    public async Task<CityLedgerDetailView?> Handle(GetCityLedgerQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var all = await accounts.ListWithBalance(query.TenantId, ct);
        var a = all.FirstOrDefault(x => x.Id == query.AccountId);
        if (a.Id == Guid.Empty)
        {
            return null;
        }

        var entries = await accounts.RecentEntries(query.TenantId, query.AccountId, RecentLimit, ct);
        return new CityLedgerDetailView(
            a.Id, a.Code, a.Name, a.Currency, a.Balance,
            entries.Select(e => new CityLedgerEntryView(e.Id, e.Direction.ToString(), e.Kind.ToString(), e.Amount.Amount, e.FolioId, e.Method, e.At)).ToList());
    }
}
