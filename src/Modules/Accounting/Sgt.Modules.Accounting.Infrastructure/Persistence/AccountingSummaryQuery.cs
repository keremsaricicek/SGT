using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Contracts;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Infrastructure.Persistence;

/// <summary>
/// Rapor kaynağı (salt okuma): mizan ve gelir/gider kalemleri. Mevcut <see cref="IReportReader"/> kullanılır (tek RepeatableRead işlem,
/// kilitli dönemler özetten, SQL'de toplama); burada yalnız sözleşme satırına eşlenir. Aralık en çok 5 yıl.
/// </summary>
internal sealed class AccountingSummaryQuery(IReportReader reader) : IAccountingSummaryQuery
{
    public async Task<IReadOnlyList<AccountingSummaryLine>> Summary(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (from > to || to > from.AddYears(5))
        {
            return [];
        }

        var rows = (await reader.Balances(tenantId, from, to, ct)).OrderBy(r => r.AccountCode, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal).ToList();
        var trial = rows.Select(r => new AccountingSummaryLine("TrialBalance", r.AccountCode, r.AccountName, r.Currency, r.Debit, r.Credit, r.Opening + r.Debit - r.Credit));
        var statement = rows.Where(r => r.Kind is AccountKind.Income or AccountKind.Expense && (r.Debit != 0 || r.Credit != 0)).Select(r => r.Kind == AccountKind.Income
            ? new AccountingSummaryLine("Income", r.AccountCode, r.AccountName, r.Currency, r.Debit, r.Credit, r.Credit - r.Debit)
            : new AccountingSummaryLine("Expense", r.AccountCode, r.AccountName, r.Currency, r.Debit, r.Credit, r.Debit - r.Credit));
        return trial.Concat(statement).ToList();
    }
}
