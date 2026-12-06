using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Employees;

public sealed record ContractView(Guid Id, string Position, string Department, string Kind, DateOnly StartDate, DateOnly? EndDate, string Currency, decimal MonthlyGross, DateTimeOffset CreatedAt);

/// <summary>Belge numarası yalnız maskeli (son 4 hane) döner.</summary>
public sealed record EmployeeView(
    Guid Id, string Number, string FirstName, string LastName, DateOnly BirthDate, string Nationality, string DocumentType, string MaskedDocumentNumber,
    string? Phone, string Status, DateOnly HireDate, DateOnly? TerminationDate, Guid? LinkedPlayerId, ContractView? CurrentContract);

public sealed record EmployeeListItem(Guid Id, string Number, string FirstName, string LastName, string Status);

public sealed record GetEmployeeQuery(TenantId TenantId, EmployeeId EmployeeId);

public sealed class GetEmployeeHandler(IEmployeeRepository employees, IClock clock) : IQueryHandler<GetEmployeeQuery, EmployeeView?>
{
    public async Task<EmployeeView?> Handle(GetEmployeeQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var e = await employees.Get(query.TenantId, query.EmployeeId, ct);
        if (e is null)
        {
            return null;
        }

        var current = await employees.CurrentContract(query.TenantId, e.Id, clock.LocalToday(), ct);
        var d = e.Details;
        return new EmployeeView(
            e.Id.Value, e.Number.Value, d.FirstName, d.LastName, d.BirthDate, d.Nationality, d.DocumentType.ToString(), d.MaskedDocumentNumber,
            d.Phone, e.Status.ToString(), e.HireDate, e.TerminationDate, e.LinkedPlayerId, current is null ? null : ToView(current));
    }

    public static ContractView ToView(EmploymentContract c) =>
        new(c.Id, c.Position, c.Department, c.Kind.ToString(), c.StartDate, c.EndDate, c.Currency, c.MonthlyGross, c.CreatedAt);
}

public sealed record ListContractsQuery(TenantId TenantId, EmployeeId EmployeeId);

public sealed class ListContractsHandler(IEmployeeRepository employees) : IQueryHandler<ListContractsQuery, Result<IReadOnlyList<ContractView>>>
{
    public async Task<Result<IReadOnlyList<ContractView>>> Handle(ListContractsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await employees.Get(query.TenantId, query.EmployeeId, ct) is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var list = await employees.Contracts(query.TenantId, query.EmployeeId, 200, ct);
        return Result.Success<IReadOnlyList<ContractView>>(list.Select(GetEmployeeHandler.ToView).ToList());
    }
}

/// <summary>Arama: ad/soyad başlangıcı, personel numarası veya belge (tür+no tam eşleşme). İmleç = son sıra numarası.</summary>
public sealed record ListEmployeesQuery(
    TenantId TenantId, EmployeeStatus? Status, string? NamePrefix, string? EmployeeNumber, IdentityDocumentType? DocumentType, string? DocumentNumber, string? Cursor, int Limit);

public sealed class ListEmployeesHandler(IEmployeeRepository employees) : IQueryHandler<ListEmployeesQuery, Result<Page<EmployeeListItem>>>
{
    public async Task<Result<Page<EmployeeListItem>>> Handle(ListEmployeesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (after, valid) = Cursors.ParseNumber(query.Cursor);
        if (!valid || (query.DocumentNumber is not null && query.DocumentType is null))
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var number = string.IsNullOrWhiteSpace(query.DocumentNumber) ? null : new string(query.DocumentNumber.Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();
        var rows = await employees.List(
            query.TenantId, new EmployeePageRequest(query.Status, query.NamePrefix?.Trim(), query.EmployeeNumber?.Trim().ToUpperInvariant(), query.DocumentType, number, after, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new Page<EmployeeListItem>(
            items.Select(r => new EmployeeListItem(r.Id, r.Number, r.FirstName, r.LastName, r.Status.ToString())).ToList(),
            rows.Count > limit ? items[^1].Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
    }
}

/// <summary>Seçim listesi için yalnız ad ve sicil numarası döner (kişisel veri yok).</summary>
public sealed record EmployeeLookupItem(Guid Id, string Number, string FirstName, string LastName);

public sealed record LookupEmployeesQuery(TenantId TenantId, string? Term, string? Cursor, int Limit);

public sealed class LookupEmployeesHandler(IEmployeeRepository employees) : IQueryHandler<LookupEmployeesQuery, Result<Page<EmployeeLookupItem>>>
{
    public async Task<Result<Page<EmployeeLookupItem>>> Handle(LookupEmployeesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (after, valid) = Cursors.ParseNumber(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await employees.Lookup(query.TenantId, query.Term?.Trim(), after, limit + 1, ct);
        var items = rows.Take(limit).ToList();
        return new Page<EmployeeLookupItem>(
            items.Select(r => new EmployeeLookupItem(r.Id, r.Number, r.FirstName, r.LastName)).ToList(),
            rows.Count > limit ? items[^1].Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
    }
}
