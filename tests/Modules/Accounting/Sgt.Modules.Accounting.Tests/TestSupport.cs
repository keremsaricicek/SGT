using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Tests;

internal static class T
{
    public static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000c1"));
    public static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 12, 4);

    public static AuditContext Audit(UserId? actor = null) => new(actor ?? UserId.New(), "MUH-1", ReasonCode.Of("ACC"), Guid.NewGuid());
}
