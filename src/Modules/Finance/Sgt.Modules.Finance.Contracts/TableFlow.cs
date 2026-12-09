using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>Bir masanın bir para biriminde, aralıktaki onaylı fill/credit toplamları (chip + plak) ve iş gününe bağlı onaylı drop (net, düzeltmeler düşülmüş).</summary>
public sealed record TableFlowDto(string TableCode, string Currency, decimal Fills, decimal Credits, decimal Drop);

/// <summary>Masa win hesabı için Finance'in onaylı masa hareketleri (Spec 057). Kiracı kapsamlıdır; kişisel veri yoktur.</summary>
public interface ITableFlowQuery
{
    /// <summary>Fill/credit: onay zamanı [from, to) içinde olanlar. Drop: sayım oturumu iş günü <paramref name="dropDate"/> olanlar.</summary>
    Task<TableFlowDto> Flow(TenantId tenantId, string tableCode, string currency, DateTimeOffset from, DateTimeOffset to, DateOnly dropDate, CancellationToken ct);
}
