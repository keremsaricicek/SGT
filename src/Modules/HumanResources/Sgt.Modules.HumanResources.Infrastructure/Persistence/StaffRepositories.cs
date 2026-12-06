using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

internal sealed class EmployeeDataEraser(HrDbContext db, PendingErasures pending) : IEmployeeDataEraser
{
    public const string MaskedText = "[anonim]";

    public async Task<IReadOnlyList<string>> Schedule(TenantId tenantId, EmployeeId employeeId, CancellationToken ct)
    {
        var keys = await db.Documents.AsNoTracking().Where(d => d.TenantId == tenantId.Value && d.EmployeeId == employeeId.Value).Select(d => d.StorageKey).ToListAsync(ct);
        pending.Items.Add((tenantId.Value, employeeId.Value));
        return keys;
    }

    /// <summary>Tetikleyiciler bu güncellemelere yalnız ilgili personel anonimleşmişse izin verir (aynı işlemde).</summary>
    public static async Task Run(HrDbContext db, Guid tenant, Guid employee, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($@"
UPDATE hr.candidates SET first_name = 'ANON', last_name = 'ANON-' || left(replace(id::text, '-', ''), 8), contact_encrypted = NULL
WHERE tenant_id = {tenant} AND hired_employee_id = {employee} AND first_name <> 'ANON'", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($@"
UPDATE hr.employee_documents SET file_name = 'ANON-' || left(replace(id::text, '-', ''), 8)
WHERE tenant_id = {tenant} AND employee_id = {employee} AND file_name NOT LIKE 'ANON-%'", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hr.performance_reviews SET comment = {MaskedText} WHERE tenant_id = {tenant} AND employee_id = {employee} AND comment <> {MaskedText}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hr.discipline_records SET description = {MaskedText} WHERE tenant_id = {tenant} AND employee_id = {employee} AND description <> {MaskedText}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hr.staff_gaming_bans SET reason = {MaskedText} WHERE tenant_id = {tenant} AND employee_id = {employee} AND reason <> {MaskedText}", ct);
    }
}

internal sealed class EmployeeAnonymizationRepository(HrDbContext db) : IEmployeeAnonymizationRepository
{
    private readonly Dictionary<Guid, EmployeeAnonymizationRow> _tracked = [];

    public async Task<EmployeeAnonymization?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.EmployeeAnonymizations.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public async Task<bool> HasPending(TenantId tenantId, EmployeeId employeeId, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var employee = employeeId.Value;
        return await db.EmployeeAnonymizations.AsNoTracking().AnyAsync(r => r.TenantId == tenant && r.EmployeeId == employee && r.Status == "Pending", ct)
            || db.EmployeeAnonymizations.Local.Any(r => r.TenantId == tenant && r.EmployeeId == employee && r.Status == "Pending");
    }

    public void Add(EmployeeAnonymization request)
    {
        var row = new EmployeeAnonymizationRow { EmployeeId = request.EmployeeId.Value };
        DecisionQuery.CopyNew(row, request);
        db.EmployeeAnonymizations.Add(row);
    }

    public void SaveDecision(EmployeeAnonymization request) => AuditMapping.CopyDecision(request.Decision, request.DecisionAudit, _tracked[request.Id]);

    public async Task<IReadOnlyList<EmployeeAnonymization>> ListForEmployee(TenantId tenantId, EmployeeId employeeId, CancellationToken ct) =>
        (await db.EmployeeAnonymizations.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value).OrderBy(r => r.RequestedAt).ThenBy(r => r.Id).ToListAsync(ct))
        .Select(ToDomain).ToList();

    private static EmployeeAnonymization ToDomain(EmployeeAnonymizationRow r) =>
        EmployeeAnonymization.Restore(r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}

internal sealed class EmployeeRepository(HrDbContext db, IPersonalDataProtector protector) : IEmployeeRepository
{
    private readonly Dictionary<Guid, EmployeeRow> _tracked = [];

    public async Task<Employee?> Get(TenantId tenantId, EmployeeId id, CancellationToken ct)
    {
        var row = await db.Employees.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id.Value, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(Employee employee)
    {
        var row = new EmployeeRow
        {
            TenantId = employee.TenantId.Value, Id = employee.Id.Value, Number = employee.Number.Value,
            Sequence = long.Parse(employee.Number.Value[1..], System.Globalization.CultureInfo.InvariantCulture),
            BirthDate = employee.Details.BirthDate, HireDate = employee.HireDate, CreatedAt = employee.CreatedAt,
        };
        AuditMapping.Copy(employee.CreatedAudit, row);
        CopyMutable(employee, row);
        db.Employees.Add(row);
        _tracked[row.Id] = row;
    }

    public void Save(Employee employee) => CopyMutable(employee, _tracked[employee.Id.Value]);

    private void CopyMutable(Employee e, EmployeeRow row)
    {
        var d = e.Details;
        row.FirstName = d.FirstName;
        row.LastName = d.LastName;
        row.BirthDate = d.BirthDate;
        row.Nationality = d.Nationality;
        var blind = protector.BlindIndex(d.DocumentNumber);
        if (row.DocumentBlindIndex != blind || row.DocumentType != d.DocumentType.ToString())
        {
            row.DocumentEncrypted = protector.Protect(d.DocumentNumber);
        }

        row.DocumentType = d.DocumentType.ToString();
        row.DocumentBlindIndex = blind;
        row.PhoneEncrypted = d.Phone is null ? null : protector.Protect(d.Phone);
        row.Status = e.Status.ToString();
        row.TerminationDate = e.TerminationDate;
        row.LinkedPlayerId = e.LinkedPlayerId;
        row.AnonymizedAt = e.AnonymizedAt;
        row.TerminatedRecordedAt = e.TerminatedRecordedAt;
    }

    public async Task<IReadOnlyDictionary<EmployeeId, string>> ActiveNumbers(TenantId tenantId, IReadOnlyCollection<EmployeeId> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var values = ids.Select(i => i.Value).ToList();
        var rows = await db.Employees.AsNoTracking().Where(r => r.TenantId == tenantId.Value && values.Contains(r.Id) && r.Status == "Active").Select(r => new { r.Id, r.Number }).ToListAsync(ct);
        return rows.ToDictionary(r => new EmployeeId(r.Id), r => r.Number);
    }

    public Task<bool> PlayerLinkedElsewhere(TenantId tenantId, Guid playerId, EmployeeId except, CancellationToken ct) =>
        db.Employees.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.LinkedPlayerId == playerId && r.Id != except.Value, ct);

    public async Task<long> NextSequence(TenantId tenantId, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "INSERT INTO hr.employee_counters (tenant_id, last_number) VALUES (@t, 1) "
            + "ON CONFLICT (tenant_id) DO UPDATE SET last_number = hr.employee_counters.last_number + 1 RETURNING last_number";
        command.Parameters.Add(new Npgsql.NpgsqlParameter("t", tenantId.Value));
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    public Task<bool> DocumentInUse(TenantId tenantId, IdentityDocumentType type, string documentNumber, EmployeeId? except, CancellationToken ct)
    {
        var blind = protector.BlindIndex(documentNumber);
        var typeName = type.ToString();
        var exceptId = except?.Value;
        return db.Employees.AsNoTracking().AnyAsync(
            r => r.TenantId == tenantId.Value && r.DocumentType == typeName && r.DocumentBlindIndex == blind && (exceptId == null || r.Id != exceptId), ct);
    }

    public async Task<IReadOnlyList<EmployeeSummary>> Lookup(TenantId tenantId, string? term, long? afterSequence, int take, CancellationToken ct)
    {
        var query = db.Employees.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.Status == "Active");
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = Like.Prefix(term);
            query = query.Where(r => EF.Functions.ILike(r.LastName, pattern, "\\") || EF.Functions.ILike(r.FirstName, pattern, "\\") || EF.Functions.ILike(r.Number, pattern, "\\"));
        }

        if (afterSequence is { } after)
        {
            query = query.Where(r => r.Sequence > after);
        }

        return await query.OrderBy(r => r.Sequence).Take(take)
            .Select(r => new EmployeeSummary(r.Id, r.Number, r.FirstName, r.LastName, EmployeeStatus.Active, r.Sequence))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EmployeeSummary>> List(TenantId tenantId, EmployeePageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Employees.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (!string.IsNullOrEmpty(page.EmployeeNumber))
        {
            var number = page.EmployeeNumber;
            query = query.Where(r => r.Number == number);
        }

        if (!string.IsNullOrEmpty(page.NamePrefix))
        {
            var pattern = Like.Prefix(page.NamePrefix);
            query = query.Where(r => EF.Functions.ILike(r.LastName, pattern, "\\") || EF.Functions.ILike(r.FirstName, pattern, "\\"));
        }

        if (page.DocumentType is { } type && !string.IsNullOrEmpty(page.DocumentNumber))
        {
            var typeName = type.ToString();
            var blind = protector.BlindIndex(page.DocumentNumber);
            query = query.Where(r => r.DocumentType == typeName && r.DocumentBlindIndex == blind);
        }

        if (page.AfterSequence is { } after)
        {
            query = query.Where(r => r.Sequence > after);
        }

        return await query.OrderBy(r => r.Sequence).Take(page.Take)
            .Select(r => new EmployeeSummary(r.Id, r.Number, r.FirstName, r.LastName, r.Status == "Active" ? EmployeeStatus.Active : EmployeeStatus.Terminated, r.Sequence))
            .ToListAsync(ct);
    }

    public void AddContract(EmploymentContract c)
    {
        var row = new ContractRow
        {
            TenantId = c.TenantId.Value, Id = c.Id, EmployeeId = c.EmployeeId.Value, Position = c.Position, Department = c.Department, Kind = c.Kind.ToString(),
            StartDate = c.StartDate, EndDate = c.EndDate, Currency = c.Currency, MonthlyGross = c.MonthlyGross, CreatedAt = c.CreatedAt,
        };
        AuditMapping.Copy(c.Audit, row);
        db.Contracts.Add(row);
    }

    public async Task<IReadOnlyList<EmploymentContract>> Contracts(TenantId tenantId, EmployeeId employeeId, int take, CancellationToken ct) =>
        (await db.Contracts.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value)
            .OrderByDescending(r => r.StartDate).ThenByDescending(r => r.CreatedAt).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();

    public async Task<EmploymentContract?> FirstContract(TenantId tenantId, EmployeeId employeeId, CancellationToken ct)
    {
        var row = await db.Contracts.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value).OrderBy(r => r.CreatedAt).FirstOrDefaultAsync(ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<EmploymentContract?> CurrentContract(TenantId tenantId, EmployeeId employeeId, DateOnly today, CancellationToken ct)
    {
        var row = await db.Contracts.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && r.StartDate <= today && (r.EndDate == null || r.EndDate >= today))
            .OrderByDescending(r => r.StartDate).ThenByDescending(r => r.CreatedAt).FirstOrDefaultAsync(ct);
        return row is null ? null : ToDomain(row);
    }

    private Employee ToDomain(EmployeeRow r) =>
        Employee.Restore(
            new EmployeeId(r.Id), new TenantId(r.TenantId), EmployeeNumber.Restore(r.Number),
            new EmployeeDetails(
                r.FirstName, r.LastName, r.BirthDate, r.Nationality, Enum.Parse<IdentityDocumentType>(r.DocumentType),
                protector.Unprotect(r.DocumentEncrypted), r.PhoneEncrypted is null ? null : protector.Unprotect(r.PhoneEncrypted)),
            r.HireDate, Enum.Parse<EmployeeStatus>(r.Status), r.TerminationDate, r.LinkedPlayerId, AuditMapping.ToAudit(r), r.CreatedAt, r.AnonymizedAt, r.TerminatedRecordedAt);

    private static EmploymentContract ToDomain(ContractRow r) =>
        EmploymentContract.Restore(
            r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), r.Position, r.Department, Enum.Parse<ContractKind>(r.Kind),
            r.StartDate, r.EndDate, r.Currency, r.MonthlyGross, AuditMapping.ToAudit(r), r.CreatedAt);
}

/// <summary>LIKE kalıbı: kullanıcı girdisindeki %, _ ve \ kaçırılır (önek araması).</summary>
internal static class Like
{
    public static string Prefix(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
}

internal sealed class EmployeeDocumentRepository(HrDbContext db) : IEmployeeDocumentRepository
{
    private readonly Dictionary<Guid, EmployeeDocumentRow> _tracked = [];

    public void Add(EmployeeDocument d)
    {
        var row = new EmployeeDocumentRow
        {
            TenantId = d.TenantId.Value, Id = d.Id, EmployeeId = d.EmployeeId.Value, Kind = d.Kind.ToString(), FileName = d.FileName, ContentType = d.ContentType,
            SizeBytes = d.SizeBytes, Sha256 = d.Sha256, StorageKey = d.StorageKey, IsArchived = d.IsArchived, UploadedAt = d.UploadedAt,
        };
        AuditMapping.Copy(d.UploadAudit, row);
        db.Documents.Add(row);
    }

    public async Task<EmployeeDocument?> Get(TenantId tenantId, EmployeeId employeeId, Guid documentId, CancellationToken ct)
    {
        var row = await db.Documents.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && r.Id == documentId, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void SaveArchive(EmployeeDocument document) => _tracked[document.Id].IsArchived = document.IsArchived;

    public async Task<IReadOnlyList<EmployeeDocument>> List(TenantId tenantId, EmployeeId employeeId, int take, CancellationToken ct) =>
        (await db.Documents.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && !r.IsArchived)
            .OrderByDescending(r => r.UploadedAt).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();

    public Task<bool> RowExists(TenantId tenantId, Guid documentId, CancellationToken ct) =>
        db.Documents.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.Id == documentId, ct);

    private static EmployeeDocument ToDomain(EmployeeDocumentRow r) =>
        EmployeeDocument.Restore(
            r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), Enum.Parse<EmployeeDocumentKind>(r.Kind), r.FileName, r.ContentType,
            r.SizeBytes, r.Sha256, r.StorageKey, r.IsArchived, AuditMapping.ToAudit(r), r.UploadedAt);
}

internal sealed class CredentialRepository(HrDbContext db) : ICredentialRepository
{
    public void Add(Credential c)
    {
        var row = new CredentialRow
        {
            TenantId = c.TenantId.Value, Id = c.Id, EmployeeId = c.EmployeeId.Value, Kind = c.Kind.ToString(), Label = c.Label,
            IssuedOn = c.IssuedOn, ExpiresOn = c.ExpiresOn, CreatedAt = c.CreatedAt,
        };
        AuditMapping.Copy(c.Audit, row);
        db.Credentials.Add(row);
    }

    public async Task<Credential?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Credentials.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyList<Credential>> List(TenantId tenantId, EmployeeId employeeId, int take, CancellationToken ct) =>
        (await db.Credentials.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value)
            .OrderByDescending(r => r.ExpiresOn).ThenBy(r => r.Id).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();

    public async Task<IReadOnlyList<ExpiringCredential>> ExpiringCurrent(TenantId tenantId, DateOnly upTo, Guid? afterId, int take, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var query = from c in db.Credentials.AsNoTracking()
                    join e in db.Employees.AsNoTracking() on new { c.TenantId, Id = c.EmployeeId } equals new { e.TenantId, e.Id }
                    where c.TenantId == tenant && e.Status == "Active" && c.ExpiresOn <= upTo
                        && !db.Credentials.Any(o => o.TenantId == c.TenantId && o.EmployeeId == c.EmployeeId && o.Kind == c.Kind && o.ExpiresOn > c.ExpiresOn)
                    select new { Credential = c, e.Number };
        if (afterId is { } after)
        {
            query = query.Where(x => x.Credential.Id.CompareTo(after) > 0);
        }

        var rows = await query.OrderBy(x => x.Credential.Id).Take(take).ToListAsync(ct);
        return rows.Select(x => new ExpiringCredential(ToDomain(x.Credential), x.Number)).ToList();
    }

    public async Task<IReadOnlySet<(Guid CredentialId, int Threshold)>> WarningsSent(TenantId tenantId, IReadOnlyCollection<Guid> credentialIds, CancellationToken ct)
    {
        var ids = credentialIds.ToList();
        var rows = await db.CredentialWarnings.AsNoTracking()
            .Where(w => w.TenantId == tenantId.Value && ids.Contains(w.CredentialId))
            .Select(w => new { w.CredentialId, w.ThresholdDays })
            .ToListAsync(ct);
        return rows.Select(w => (w.CredentialId, w.ThresholdDays)).ToHashSet();
    }

    public void AddWarning(TenantId tenantId, Guid credentialId, int threshold, Guid eventId, DateTimeOffset at) =>
        db.CredentialWarnings.Add(new CredentialWarningRow { TenantId = tenantId.Value, CredentialId = credentialId, ThresholdDays = threshold, EventId = eventId, SentAt = at });

    private static Credential ToDomain(CredentialRow r) =>
        Credential.Restore(
            r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), Enum.Parse<CredentialKind>(r.Kind), r.Label, r.IssuedOn, r.ExpiresOn, AuditMapping.ToAudit(r), r.CreatedAt);
}
