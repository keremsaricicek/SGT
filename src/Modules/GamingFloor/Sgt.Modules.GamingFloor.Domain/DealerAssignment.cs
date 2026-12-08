using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Domain;

public static class DealerErrors
{
    public static readonly Error InvalidDealerCode = new("Floor.Dealer.InvalidCode", "Dealer kodu 1-20 karakter (A-Z, 0-9, -) olmalıdır.");
    public static readonly Error InvalidDealerId = new("Floor.Dealer.InvalidId", "Dealer kimliği gerekli.");
    public static readonly Error AssignmentNotFound = new("Floor.Dealer.AssignmentNotFound", "Dealer ataması bulunamadı.", ErrorKind.NotFound);
}

/// <summary>
/// Dealer-masa ataması (rotasyon kaydı). Bir dealer aynı anda tek masada, bir masada aynı anda tek dealer vardır (veritabanında kısmi benzersiz dizin).
/// Atama silinmez/değişmez; yalnız bitiş zamanı bir kez yazılır. Dealer kodu personel kısa kodudur; kişisel veri yazılmaz.
/// </summary>
public sealed class DealerAssignment
{
    private DealerAssignment(Guid id, TenantId tenantId, Guid tableId, string tableCode, Guid dealerId, string dealerCode, DateTimeOffset startedAt, DateTimeOffset? endedAt, AuditContext audit)
    {
        Id = id;
        TenantId = tenantId;
        TableId = tableId;
        TableCode = tableCode;
        DealerId = dealerId;
        DealerCode = dealerCode;
        StartedAt = startedAt;
        EndedAt = endedAt;
        Audit = audit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid TableId { get; }

    public string TableCode { get; }

    public Guid DealerId { get; }

    public string DealerCode { get; }

    public DateTimeOffset StartedAt { get; }

    public DateTimeOffset? EndedAt { get; private set; }

    public AuditContext Audit { get; }

    public bool IsOpen => EndedAt is null;

    public static string? NormalizeCode(string? code)
    {
        var c = (code ?? string.Empty).Trim().ToUpperInvariant();
        return c.Length is >= 1 and <= 20 && c.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch) || ch == '-') ? c : null;
    }

    public static Result<DealerAssignment> Start(Guid id, GamingTable table, Guid dealerId, string? dealerCode, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(audit);
        var code = NormalizeCode(dealerCode);
        if (dealerId == Guid.Empty)
        {
            return DealerErrors.InvalidDealerId;
        }

        if (code is null)
        {
            return DealerErrors.InvalidDealerCode;
        }

        return table.IsActive ? new DealerAssignment(id, table.TenantId, table.Id, table.Code, dealerId, code, now, null, audit) : FloorErrors.TableInactive;
    }

    public static DealerAssignment Restore(Guid id, TenantId tenantId, Guid tableId, string tableCode, Guid dealerId, string dealerCode, DateTimeOffset startedAt, DateTimeOffset? endedAt, AuditContext audit) =>
        new(id, tenantId, tableId, tableCode, dealerId, dealerCode, startedAt, endedAt, audit);

    public bool SameRequest(Guid tableId, Guid dealerId, string? dealerCode) => TableId == tableId && DealerId == dealerId && DealerCode == NormalizeCode(dealerCode);

    /// <summary>Atamayı bitirir; zaten bitmişse false (etkisiz tekrar).</summary>
    public bool End(DateTimeOffset at)
    {
        if (EndedAt is not null)
        {
            return false;
        }

        EndedAt = at;
        return true;
    }
}
