using Sgt.Modules.Accounting.Application.Reports;
using Sgt.Modules.Accounting.Domain;
using Sgt.Modules.Accounting.Application.Ports;

namespace Sgt.Modules.Accounting.Tests;

public sealed class ReportTests
{
    private static BalanceRow Row(string code, AccountKind kind, string currency, decimal opening, decimal debit, decimal credit) =>
        new(code, $"H{code}", kind, currency, opening, opening, debit, credit, debit, credit);

    // Dönem öncesi: nakit 1000 / sermaye 1000. Dönemde: 300 satış (nakit), 100 gider (nakit).
    private static readonly BalanceRow[] Rows =
    [
        Row("100", AccountKind.Asset, "TRY", 1000m, 300m, 100m),
        Row("500", AccountKind.Equity, "TRY", -1000m, 0m, 0m),
        Row("600", AccountKind.Income, "TRY", 0m, 0m, 300m),
        Row("770", AccountKind.Expense, "TRY", 0m, 100m, 0m),
    ];

    [Fact]
    public async Task Trial_balance_totals_balance_and_closing_equals_opening_plus_movement()
    {
        var result = await new TrialBalanceHandler(new FakeReader(Rows)).Handle(new TrialBalanceQuery(T.Tenant, new DateOnly(2026, 12, 1), T.Today), default);

        var report = result.Value;
        Assert.Equal(1200m, report.Lines.Single(l => l.AccountCode == "100").Closing);
        var total = Assert.Single(report.Totals);
        Assert.Equal(400m, total.Debit);
        Assert.Equal(400m, total.Credit);
        Assert.True(total.IsBalanced);
    }

    [Fact]
    public async Task Balance_sheet_equation_holds_with_current_result()
    {
        // Bilanço için okuyucu asOf itibarıyla birikmiş bakiyeyi Opening'de verir.
        BalanceRow[] cumulative =
        [
            Row("100", AccountKind.Asset, "TRY", 1200m, 0m, 0m),
            Row("500", AccountKind.Equity, "TRY", -1000m, 0m, 0m),
            Row("600", AccountKind.Income, "TRY", -300m, 0m, 0m),
            Row("770", AccountKind.Expense, "TRY", 100m, 0m, 0m),
        ];
        var sheet = (await new BalanceSheetHandler(new FakeReader(cumulative)).Handle(new BalanceSheetQuery(T.Tenant, T.Today), default)).Value;

        var total = Assert.Single(sheet.Totals);
        Assert.Equal(1200m, total.Assets);
        Assert.Equal(1000m, total.LiabilitiesAndEquity);
        Assert.Equal(200m, total.NetResult);
        Assert.True(total.IsBalanced);
        Assert.Equal(sheet.AssetsTry, sheet.LiabilitiesAndEquityTry + sheet.NetResultTry);
    }

    [Fact]
    public async Task Income_statement_nets_income_and_expense()
    {
        var statement = (await new IncomeStatementHandler(new FakeReader(Rows)).Handle(new IncomeStatementQuery(T.Tenant, new DateOnly(2026, 12, 1), T.Today), default)).Value;

        var total = Assert.Single(statement.Totals);
        Assert.Equal((300m, 100m, 200m), (total.Income, total.Expense, total.Net));
        Assert.Equal(200m, total.NetTry);
    }

    [Fact]
    public async Task Invalid_ranges_are_rejected()
    {
        var reader = new FakeReader(Rows);
        Assert.Equal(AccountingErrors.InvalidRange, (await new TrialBalanceHandler(reader).Handle(new TrialBalanceQuery(T.Tenant, T.Today, T.Today.AddDays(-1)), default)).Error);
        Assert.Equal(AccountingErrors.InvalidRange, (await new IncomeStatementHandler(reader).Handle(new IncomeStatementQuery(T.Tenant, T.Today, T.Today.AddYears(6)), default)).Error);
    }
}
