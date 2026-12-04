using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Domain;

/// <summary>Casino barı salon içinde masaya/makineye servis yapar; restoran adisyonlu masa servisidir. Oda servisi yoktur.</summary>
public enum OutletKind
{
    CasinoBar,
    Restaurant,
}

/// <summary>Satış yeri (Spec 031 KK1). Tanımlandıktan sonra değişmez.</summary>
public sealed class Outlet
{
    private readonly List<FbChange> _pending = [];

    private Outlet(Guid id, TenantId tenantId, string code, string name, OutletKind kind)
    {
        Id = id;
        TenantId = tenantId;
        Code = code;
        Name = name;
        Kind = kind;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public string Name { get; }

    public OutletKind Kind { get; }

    public IReadOnlyList<FbChange> PendingChanges => _pending;

    public static Result<Outlet> Define(Guid id, TenantId tenantId, string code, string name, OutletKind kind, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cleanCode = (code ?? string.Empty).Trim().ToUpperInvariant();
        var cleanName = (name ?? string.Empty).Trim();
        if (cleanCode.Length is 0 or > 20 || cleanName.Length is 0 or > 100)
        {
            return FbErrors.NameRequired;
        }

        if (!Enum.IsDefined(kind))
        {
            return FbErrors.InvalidOutletKind;
        }

        var outlet = new Outlet(id, tenantId, cleanCode, cleanName, kind);
        outlet._pending.Add(new FbChange(Guid.NewGuid(), "OutletDefined", $"{cleanCode} {kind}", audit, at));
        return outlet;
    }

    public static Outlet Restore(Guid id, TenantId tenantId, string code, string name, OutletKind kind) => new(id, tenantId, code, name, kind);

    public void ClearPendingChanges() => _pending.Clear();
}
