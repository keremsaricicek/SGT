using Sgt.BuildingBlocks;
using Sgt.Modules.Identity.Application.Ports;

namespace Sgt.Modules.Identity.Application.Licensing;

public sealed record GetMyLicensesQuery(TenantId TenantId);

/// <summary>Müşterinin lisansındaki ürünler (Core her zaman dahil): Core, SPlus, SSlot, SVista, Assistant. Kişisel veri yok.</summary>
public sealed record LicensesView(IReadOnlyList<string> Products);

public sealed class GetMyLicensesHandler(ILicensedProducts licenses) : IQueryHandler<GetMyLicensesQuery, LicensesView>
{
    public async Task<LicensesView> Handle(GetMyLicensesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var products = await licenses.For(query.TenantId, ct);
        return new LicensesView(products.Select(p => p.ToString()).Order(StringComparer.Ordinal).ToList());
    }
}
