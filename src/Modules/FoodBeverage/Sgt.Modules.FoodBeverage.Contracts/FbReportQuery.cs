using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Contracts;

/// <summary>Kapanan adisyonlardaki (kapanış zamanı [from, to)) ürün satışı; ters kalemler net düşer. SalesAmount = adet × birim fiyat (kayıtlı fiyat).</summary>
public sealed record FbProductSales(string Product, string Currency, decimal Quantity, decimal SalesAmount);

/// <summary>Aynı adisyonlarda Comp yöntemiyle ödenen tutar.</summary>
public sealed record FbCompTotal(string Currency, decimal Amount);

/// <summary>Malzeme bakiyesi (miktar; maliyet bilgisi yoktur).</summary>
public sealed record FbStockBalance(string Item, string Unit, decimal Balance);

public interface IFbReportQuery
{
    Task<IReadOnlyList<FbProductSales>> Sales(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    Task<IReadOnlyList<FbCompTotal>> Comps(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    /// <summary>Stok bakiyesi <paramref name="at"/> anında (şimdiki bakiye − sonraki hareketler).</summary>
    Task<IReadOnlyList<FbStockBalance>> StockAt(TenantId tenantId, DateTimeOffset at, CancellationToken ct);
}
