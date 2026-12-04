using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Reports;

public sealed record TrialBalanceQuery(TenantId TenantId, DateOnly From, DateOnly To);

public sealed record BalanceSheetQuery(TenantId TenantId, DateOnly AsOf);

public sealed record IncomeStatementQuery(TenantId TenantId, DateOnly From, DateOnly To);

public sealed record TrialBalanceLine(
    string AccountCode, string AccountName, string Kind, string Currency, decimal Opening, decimal Debit, decimal Credit, decimal Closing,
    decimal OpeningTry, decimal DebitTry, decimal CreditTry, decimal ClosingTry);

/// <summary>Para birimi başına toplamlar: Debit = Credit olmalıdır (IsBalanced); Opening ve Closing toplamları sıfırdır.</summary>
public sealed record TrialBalanceTotal(string Currency, decimal Debit, decimal Credit, bool IsBalanced);

/// <summary>TRY karşılığı toplamı (tüm para birimleri): yevmiye başına TRY toplamı sıfır olduğundan Debit = Credit olmalıdır.</summary>
public sealed record TrialBalanceTryTotal(decimal Debit, decimal Credit, bool IsBalanced);

public sealed record TrialBalance(DateOnly From, DateOnly To, IReadOnlyList<TrialBalanceLine> Lines, IReadOnlyList<TrialBalanceTotal> Totals, TrialBalanceTryTotal TryTotal);

public sealed record StatementLine(string AccountCode, string AccountName, string Currency, decimal Amount, decimal TryAmount);

/// <summary>Varlıklar = Kaynaklar + Dönem net sonucu; IsBalanced para birimi başına denkliği gösterir.</summary>
public sealed record BalanceSheetTotal(string Currency, decimal Assets, decimal LiabilitiesAndEquity, decimal NetResult, bool IsBalanced);

public sealed record BalanceSheet(
    DateOnly AsOf, IReadOnlyList<StatementLine> Assets, IReadOnlyList<StatementLine> Liabilities, IReadOnlyList<StatementLine> Equity,
    IReadOnlyList<BalanceSheetTotal> Totals, decimal AssetsTry, decimal LiabilitiesAndEquityTry, decimal NetResultTry, bool IsBalancedTry);

public sealed record IncomeStatementTotal(string Currency, decimal Income, decimal Expense, decimal Net, decimal IncomeTry, decimal ExpenseTry, decimal NetTry);

public sealed record IncomeStatement(
    DateOnly From, DateOnly To, IReadOnlyList<StatementLine> Income, IReadOnlyList<StatementLine> Expense, IReadOnlyList<IncomeStatementTotal> Totals);

internal static class ReportRange
{
    public const int MaxYears = 5;

    public static bool IsValid(DateOnly from, DateOnly to) => from <= to && to <= from.AddYears(MaxYears);
}

public sealed class TrialBalanceHandler(IReportReader reader) : IQueryHandler<TrialBalanceQuery, Result<TrialBalance>>
{
    public async Task<Result<TrialBalance>> Handle(TrialBalanceQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!ReportRange.IsValid(query.From, query.To))
        {
            return AccountingErrors.InvalidRange;
        }

        var rows = await reader.Balances(query.TenantId, query.From, query.To, ct);
        var lines = rows
            .OrderBy(r => r.AccountCode, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal)
            .Select(r => new TrialBalanceLine(
                r.AccountCode, r.AccountName, r.Kind.ToString(), r.Currency, r.Opening, r.Debit, r.Credit, r.Opening + r.Debit - r.Credit,
                r.OpeningTry, r.DebitTry, r.CreditTry, r.OpeningTry + r.DebitTry - r.CreditTry))
            .ToList();
        var totals = lines.GroupBy(l => l.Currency).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new TrialBalanceTotal(g.Key, g.Sum(l => l.Debit), g.Sum(l => l.Credit), g.Sum(l => l.Debit) == g.Sum(l => l.Credit) && g.Sum(l => l.Opening) == 0))
            .ToList();
        var debitTry = lines.Sum(l => l.DebitTry);
        var creditTry = lines.Sum(l => l.CreditTry);
        return new TrialBalance(query.From, query.To, lines, totals, new TrialBalanceTryTotal(debitTry, creditTry, debitTry == creditTry && lines.Sum(l => l.OpeningTry) == 0));
    }
}

public sealed class BalanceSheetHandler(IReportReader reader) : IQueryHandler<BalanceSheetQuery, Result<BalanceSheet>>
{
    public async Task<Result<BalanceSheet>> Handle(BalanceSheetQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        // from = asOf + 1: asOf dahil tüm hareketler "açılış" (birikmiş bakiye) olur.
        var rows = await reader.Balances(query.TenantId, query.AsOf.AddDays(1), query.AsOf, ct);
        static StatementLine Line(BalanceRow r, decimal sign) => new(r.AccountCode, r.AccountName, r.Currency, sign * r.Opening, sign * r.OpeningTry);
        var ordered = rows.Where(r => r.Opening != 0 || r.OpeningTry != 0).OrderBy(r => r.AccountCode, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal).ToList();
        var assets = ordered.Where(r => r.Kind == AccountKind.Asset).Select(r => Line(r, 1)).ToList();
        var liabilities = ordered.Where(r => r.Kind == AccountKind.Liability).Select(r => Line(r, -1)).ToList();
        var equity = ordered.Where(r => r.Kind == AccountKind.Equity).Select(r => Line(r, -1)).ToList();
        var pnl = ordered.Where(r => r.Kind is AccountKind.Income or AccountKind.Expense).ToList();

        var totals = ordered.Select(r => r.Currency).Distinct().OrderBy(c => c, StringComparer.Ordinal).Select(currency =>
        {
            var a = assets.Where(l => l.Currency == currency).Sum(l => l.Amount);
            var net = -pnl.Where(r => r.Currency == currency).Sum(r => r.Opening);
            var le = liabilities.Where(l => l.Currency == currency).Sum(l => l.Amount) + equity.Where(l => l.Currency == currency).Sum(l => l.Amount);
            return new BalanceSheetTotal(currency, a, le, net, a == le + net);
        }).ToList();

        var netTry = -pnl.Sum(r => r.OpeningTry);
        var assetsTry = assets.Sum(l => l.TryAmount);
        var liabilitiesAndEquityTry = liabilities.Sum(l => l.TryAmount) + equity.Sum(l => l.TryAmount);
        return new BalanceSheet(query.AsOf, assets, liabilities, equity, totals, assetsTry, liabilitiesAndEquityTry, netTry, assetsTry == liabilitiesAndEquityTry + netTry);
    }
}

public sealed class IncomeStatementHandler(IReportReader reader) : IQueryHandler<IncomeStatementQuery, Result<IncomeStatement>>
{
    public async Task<Result<IncomeStatement>> Handle(IncomeStatementQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!ReportRange.IsValid(query.From, query.To))
        {
            return AccountingErrors.InvalidRange;
        }

        var rows = (await reader.Balances(query.TenantId, query.From, query.To, ct))
            .Where(r => r.Kind is AccountKind.Income or AccountKind.Expense && (r.Debit != 0 || r.Credit != 0))
            .OrderBy(r => r.AccountCode, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal)
            .ToList();

        // Gelir: alacak − borç; gider: borç − alacak (her ikisi de pozitif = normal yön).
        var income = rows.Where(r => r.Kind == AccountKind.Income).Select(r => new StatementLine(r.AccountCode, r.AccountName, r.Currency, r.Credit - r.Debit, r.CreditTry - r.DebitTry)).ToList();
        var expense = rows.Where(r => r.Kind == AccountKind.Expense).Select(r => new StatementLine(r.AccountCode, r.AccountName, r.Currency, r.Debit - r.Credit, r.DebitTry - r.CreditTry)).ToList();
        var totals = rows.Select(r => r.Currency).Distinct().OrderBy(c => c, StringComparer.Ordinal).Select(currency =>
        {
            var i = income.Where(l => l.Currency == currency).Sum(l => l.Amount);
            var e = expense.Where(l => l.Currency == currency).Sum(l => l.Amount);
            var iTry = income.Where(l => l.Currency == currency).Sum(l => l.TryAmount);
            var eTry = expense.Where(l => l.Currency == currency).Sum(l => l.TryAmount);
            return new IncomeStatementTotal(currency, i, e, i - e, iTry, eTry, iTry - eTry);
        }).ToList();
        return new IncomeStatement(query.From, query.To, income, expense, totals);
    }
}
