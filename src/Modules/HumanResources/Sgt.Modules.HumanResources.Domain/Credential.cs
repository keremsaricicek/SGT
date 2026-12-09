using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

public enum CredentialKind
{
    WorkPermit,
    Visa,
    License,
    Certificate,
}

/// <summary>Süreli belge (çalışma izni, vize, lisans, sertifika). Append-only; yenileme yeni kayıttır.</summary>
public sealed class Credential
{
    private Credential(
        Guid id, TenantId tenantId, EmployeeId employeeId, CredentialKind kind, string label, DateOnly? issuedOn, DateOnly expiresOn,
        AuditContext audit, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        Kind = kind;
        Label = label;
        IssuedOn = issuedOn;
        ExpiresOn = expiresOn;
        Audit = audit;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public CredentialKind Kind { get; }

    /// <summary>Kısa etiket (ör. "Çalışma izni 2027"). Belge numarası/kişisel veri yazılmaz.</summary>
    public string Label { get; }

    public DateOnly? IssuedOn { get; }

    public DateOnly ExpiresOn { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset CreatedAt { get; }

    public static Result<Credential> Create(
        Guid id, Employee employee, CredentialKind kind, string? label, DateOnly? issuedOn, DateOnly expiresOn, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        var text = label?.Trim() ?? string.Empty;
        if (!Enum.IsDefined(kind) || text.Length is 0 or > 100 || expiresOn.Year < 1990 || (issuedOn is { } issued && issued > expiresOn))
        {
            return HrErrors.InvalidCredential;
        }

        return new Credential(id, employee.TenantId, employee.Id, kind, text, issuedOn, expiresOn, audit, at);
    }

    public static Credential Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, CredentialKind kind, string label, DateOnly? issuedOn, DateOnly expiresOn,
        AuditContext audit, DateTimeOffset createdAt) =>
        new(id, tenantId, employeeId, kind, label, issuedOn, expiresOn, audit, createdAt);

    public bool IsSameAs(CredentialKind kind, string label, DateOnly? issuedOn, DateOnly expiresOn) =>
        Kind == kind && Label == label.Trim() && IssuedOn == issuedOn && ExpiresOn == expiresOn;
}

/// <summary>Süre dolum eşiği kuralı: kalan günün düştüğü en küçük eşik; hiçbirine düşmezse uyarı yok.</summary>
public static class CredentialAlertRule
{
    public static IReadOnlyList<int> DefaultThresholds { get; } = [30, 7, 0];

    public static Result<IReadOnlyList<int>> Normalize(IReadOnlyList<int>? thresholds)
    {
        var list = (thresholds is { Count: > 0 } ? thresholds : DefaultThresholds).Distinct().OrderBy(t => t).ToList();
        return list.Count > 5 || list.Any(t => t is < 0 or > 365)
            ? HrErrors.InvalidThresholds
            : Result.Success<IReadOnlyList<int>>(list);
    }

    /// <summary>Kalan gün eşiklerden en küçüğüne (kalan ≤ eşik) göre belirlenir; yoksa null.</summary>
    public static int? Applicable(int daysLeft, IReadOnlyList<int> thresholdsAscending)
    {
        ArgumentNullException.ThrowIfNull(thresholdsAscending);
        foreach (var t in thresholdsAscending)
        {
            if (daysLeft <= t)
            {
                return t;
            }
        }

        return null;
    }
}
