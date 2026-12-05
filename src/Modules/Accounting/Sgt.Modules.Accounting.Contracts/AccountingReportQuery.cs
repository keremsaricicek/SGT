using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Contracts;

/// <summary>
/// Dönem özeti satırı. Section: TrialBalance (mizan, tüm hesaplar), Income, Expense (gelir tablosu kalemleri).
/// Balance: mizanda kapanış bakiyesi (borç − alacak); Income/Expense'te normal yönde pozitif tutar.
/// </summary>
public sealed record AccountingSummaryLine(string Section, string AccountCode, string AccountName, string Currency, decimal Debit, decimal Credit, decimal Balance);

public interface IAccountingSummaryQuery
{
    /// <summary>[from, to] (iş günü, uçlar dahil) aralığının özeti; tutarlı (RepeatableRead) okuma.</summary>
    Task<IReadOnlyList<AccountingSummaryLine>> Summary(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);
}
