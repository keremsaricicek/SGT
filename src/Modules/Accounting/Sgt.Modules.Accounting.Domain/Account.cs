using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Domain;

public enum AccountKind
{
    Asset,
    Liability,
    Equity,
    Income,
    Expense,
}

/// <summary>
/// Hesap planı kalemi (Tek Düzen Hesap Planı). Kod ve tür tanımdan sonra değişmez; hesap silinmez, pasife alınır (Spec 034 KK1-KK3).
/// Alt hesap kodu "100.01" biçimindedir ve üst hesabı ("100") aynı türdedir.
/// </summary>
public sealed class Account
{
    public const int MaxCodeLength = 20;
    public const int MaxNameLength = 150;

    private Account(TenantId tenantId, string code, string name, AccountKind kind, bool isActive, AuditContext audit, DateTimeOffset createdAt)
    {
        TenantId = tenantId;
        Code = code;
        Name = name;
        Kind = kind;
        IsActive = isActive;
        Audit = audit;
        CreatedAt = createdAt;
    }

    public TenantId TenantId { get; }

    public string Code { get; }

    public string Name { get; }

    public AccountKind Kind { get; }

    public bool IsActive { get; private set; }

    public AuditContext Audit { get; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>Alt hesapta üst hesap kodu; ana hesapta null.</summary>
    public string? ParentCode => ParentOf(Code);

    public static string? ParentOf(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var dot = code.LastIndexOf('.');
        return dot < 0 ? null : code[..dot];
    }

    public static bool IsValidCode(string? code) =>
        !string.IsNullOrEmpty(code) && code.Length <= MaxCodeLength
        && code.Split('.').All(part => part.Length > 0 && part.All(char.IsAsciiDigit));

    public static Result<Account> Define(TenantId tenantId, string? code, string? name, AccountKind kind, Account? parent, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var trimmedCode = code?.Trim();
        if (!IsValidCode(trimmedCode))
        {
            return AccountingErrors.InvalidAccountCode;
        }

        var trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > MaxNameLength)
        {
            return AccountingErrors.InvalidAccountName;
        }

        if (!Enum.IsDefined(kind))
        {
            return AccountingErrors.InvalidAccountKind;
        }

        if (ParentOf(trimmedCode!) is not null)
        {
            if (parent is null || parent.Code != ParentOf(trimmedCode!))
            {
                return AccountingErrors.ParentAccountMissing;
            }

            if (parent.Kind != kind)
            {
                return AccountingErrors.ParentKindMismatch;
            }
        }

        return new Account(tenantId, trimmedCode!, trimmedName, kind, true, audit, at);
    }

    public static Account Restore(TenantId tenantId, string code, string name, AccountKind kind, bool isActive, AuditContext audit, DateTimeOffset createdAt) =>
        new(tenantId, code, name, kind, isActive, audit, createdAt);

    public void Deactivate() => IsActive = false;
}
