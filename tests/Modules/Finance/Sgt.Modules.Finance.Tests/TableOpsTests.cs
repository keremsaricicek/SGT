using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 055 (fill/credit) ve Spec 056 (drop sayımı) alan kuralları.</summary>
public sealed class TableOpsTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;
    private static readonly VaultPolicy Policy = VaultPolicy.Default;
    private static readonly UserId Maker = new(Guid.Parse("00000000-0000-0000-0000-0000000000c1"));
    private static readonly UserId Checker = new(Guid.Parse("00000000-0000-0000-0000-0000000000c2"));

    private static AuditContext By(UserId u) => VaultOperationTests.By(u);

    private static DrawerAmount Line(Instrument i, string c, decimal a) => new(i, c, a);

    private static TableContext Table(bool open = true, bool active = true, decimal chips = 0m) =>
        new("BJ-01", "TRY", active, open, new TableStock(new Dictionary<(Instrument, string), decimal> { [(Instrument.Chips, "TRY")] = chips }));

    private static Vault FundedVault()
    {
        var vault = Vault.Empty(Tenant);
        VaultOperationTests.Approved(vault, VaultOperationKind.ExternalIn, null, Line(Instrument.Chips, "TRY", 100_000m), Line(Instrument.Cash, "TRY", 50_000m));
        return vault;
    }

    private static VaultOperation Fill(Vault vault, decimal amount, TableContext? table = null) =>
        VaultOperation.RequestTableMovement(Guid.NewGuid(), vault, VaultOperationKind.TableFill, table ?? Table(), [Line(Instrument.Chips, "TRY", amount)], "Doldurma", Policy, By(Maker), Now).Value;

    [Fact]
    public void Fill_is_always_four_eyes_and_moves_vault_to_table_with_balanced_ledger()
    {
        var vault = FundedVault();
        var op = Fill(vault, 10_000m);

        Assert.True(op.SecondApprovalRequired);
        Assert.Equal(100_000m, vault.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(FourEyesDecision.SameUser, op.Decide(vault, null, true, Policy, By(Maker), Now, Table()).Error);
        Assert.True(op.Decide(vault, null, true, Policy, By(Checker), Now, Table()).IsSuccess);

        Assert.Equal(90_000m, vault.Balance(Instrument.Chips, "TRY"));
        Assert.Equal(0m, op.Entries.Sum(e => e.Amount));
        Assert.Contains(op.Entries, e => e.Account == LedgerAccount.Table && e.TableCode == "BJ-01" && e.Amount == 10_000m);
    }

    [Fact]
    public void Fill_rejects_cash_closed_or_inactive_table_wrong_currency_and_overdrawn_vault()
    {
        var vault = FundedVault();
        Result<VaultOperation> Req(TableContext t, params DrawerAmount[] lines) =>
            VaultOperation.RequestTableMovement(Guid.NewGuid(), vault, VaultOperationKind.TableFill, t, lines, "x", Policy, By(Maker), Now);

        Assert.Equal(FinanceErrors.TableInstrumentInvalid, Req(Table(), Line(Instrument.Cash, "TRY", 1m)).Error);
        Assert.Equal(FinanceErrors.TableNotOpenForMovement, Req(Table(open: false), Line(Instrument.Chips, "TRY", 1m)).Error);
        Assert.Equal(FinanceErrors.TableInactive, Req(Table(active: false), Line(Instrument.Chips, "TRY", 1m)).Error);
        Assert.Equal(FinanceErrors.TableCurrencyMismatch, Req(Table(), Line(Instrument.Chips, "EUR", 1m)).Error);
        Assert.Equal(FinanceErrors.InsufficientVault, Req(Table(), Line(Instrument.Chips, "TRY", 100_000.01m)).Error);
        Assert.Equal(FinanceErrors.InvalidAmount, Req(Table(), Line(Instrument.Chips, "TRY", 0.001m)).Error);
    }

    [Fact]
    public void Approval_rereads_table_state_and_vault_so_a_stale_request_cannot_post()
    {
        var vault = FundedVault();
        var op = Fill(vault, 60_000m);
        var other = Fill(vault, 60_000m);
        Assert.True(op.Decide(vault, null, true, Policy, By(Checker), Now, Table()).IsSuccess);

        Assert.Equal(FinanceErrors.InsufficientVault, other.Decide(vault, null, true, Policy, By(Checker), Now, Table()).Error);
        var closed = Fill(vault, 1m);
        Assert.Equal(FinanceErrors.TableNotOpenForMovement, closed.Decide(vault, null, true, Policy, By(Checker), Now, Table(open: false)).Error);
        Assert.Equal(FinanceErrors.TableNotFound, closed.Decide(vault, null, true, Policy, By(Checker), Now).Error);
        Assert.True(closed.Decide(vault, null, false, Policy, By(Checker), Now).IsSuccess);
        Assert.Empty(closed.Entries);
    }

    [Fact]
    public void Credit_cannot_exceed_table_ledger_stock_and_returns_value_to_vault()
    {
        var vault = FundedVault();
        Result<VaultOperation> Credit(decimal amount, decimal stock) =>
            VaultOperation.RequestTableMovement(Guid.NewGuid(), vault, VaultOperationKind.TableCredit, Table(chips: stock), [Line(Instrument.Chips, "TRY", amount)], "İade", Policy, By(Maker), Now);

        Assert.Equal(FinanceErrors.TableStockInsufficient, Credit(5_000.01m, 5_000m).Error);
        var op = Credit(5_000m, 5_000m).Value;
        Assert.True(op.Decide(vault, null, true, Policy, By(Checker), Now, Table(chips: 5_000m)).IsSuccess);
        Assert.Equal(105_000m, vault.Balance(Instrument.Chips, "TRY"));
        Assert.Contains(op.Entries, e => e.Account == LedgerAccount.Table && e.Amount == -5_000m);
        Assert.Equal(0m, op.Entries.Sum(e => e.Amount));
    }

    [Fact]
    public void Note_is_required()
    {
        Assert.Equal(FinanceErrors.NoteRequired,
            VaultOperation.RequestTableMovement(Guid.NewGuid(), FundedVault(), VaultOperationKind.TableFill, Table(), [Line(Instrument.Chips, "TRY", 1m)], " ", Policy, By(Maker), Now).Error);
    }

    private static VaultOperation Drop(Vault vault, decimal counted, decimal expected, Guid? session = null) =>
        VaultOperation.RequestDropCount(Guid.NewGuid(), vault, session ?? Guid.NewGuid(), "bj-01", [Line(Instrument.Cash, "TRY", counted)], [Line(Instrument.Cash, "TRY", expected)], "Sayım", By(Maker), Now).Value;

    [Fact]
    public void Drop_count_is_four_eyes_moves_cash_to_vault_and_records_expected_vs_counted()
    {
        var vault = Vault.Empty(Tenant);
        var op = Drop(vault, 12_000m, 11_500m);

        Assert.True(op.SecondApprovalRequired);
        Assert.Equal("BJ-01", op.Table!.TableCode);
        Assert.False(op.Table.VarianceFlagged);
        Assert.Equal(FourEyesDecision.SameUser, op.Decide(vault, null, true, Policy, By(Maker), Now).Error);
        Assert.True(op.Decide(vault, null, true, Policy, By(Checker), Now).IsSuccess);

        Assert.Equal(12_000m, vault.Balance(Instrument.Cash, "TRY"));
        var result = Assert.Single(op.CountResults);
        Assert.Equal((11_500m, 12_000m, 500m), (result.Expected, result.Counted, result.Variance));
        Assert.Equal(0m, op.Entries.Sum(e => e.Amount));
        Assert.Contains(op.Entries, e => e.Account == LedgerAccount.Drop && e.Amount == -12_000m);
    }

    [Fact]
    public void Drop_variance_at_or_above_threshold_is_flagged_both_ways()
    {
        var vault = Vault.Empty(Tenant);
        Assert.True(Drop(vault, 12_000m, 11_000m).Table!.VarianceFlagged);
        Assert.True(Drop(vault, 10_000m, 11_000m).Table!.VarianceFlagged);
        Assert.False(Drop(vault, 11_999.99m, 11_000m).Table!.VarianceFlagged);
    }

    [Fact]
    public void Drop_rejects_non_cash_missing_or_mismatched_expected_and_missing_note()
    {
        var vault = Vault.Empty(Tenant);
        Result<VaultOperation> Req(DrawerAmount[] counted, DrawerAmount[] expected, string? note = "x") =>
            VaultOperation.RequestDropCount(Guid.NewGuid(), vault, Guid.NewGuid(), "BJ-01", counted, expected, note, By(Maker), Now);

        Assert.Equal(FinanceErrors.DropCashOnly, Req([Line(Instrument.Chips, "TRY", 1m)], [Line(Instrument.Chips, "TRY", 1m)]).Error);
        Assert.Equal(FinanceErrors.DropExpectedMismatch, Req([Line(Instrument.Cash, "TRY", 1m)], []).Error);
        Assert.Equal(FinanceErrors.DropExpectedMismatch, Req([Line(Instrument.Cash, "TRY", 1m)], [Line(Instrument.Cash, "EUR", 1m)]).Error);
        Assert.Equal(FinanceErrors.DropExpectedMismatch, Req([Line(Instrument.Cash, "TRY", 1m)], [Line(Instrument.Cash, "TRY", -1m)]).Error);
        Assert.Equal(FinanceErrors.NoteRequired, Req([Line(Instrument.Cash, "TRY", 1m)], [Line(Instrument.Cash, "TRY", 1m)], "").Error);
    }

    [Fact]
    public void Drop_correction_reverses_the_approved_count_with_four_eyes_and_needs_vault_cash()
    {
        var vault = Vault.Empty(Tenant);
        var original = Drop(vault, 5_000m, 5_000m);
        Assert.Equal(FinanceErrors.DropNotApproved, VaultOperation.RequestDropCorrection(Guid.NewGuid(), vault, original, "x", By(Maker), Now).Error);
        original.Decide(vault, null, true, Policy, By(Checker), Now);

        var correction = VaultOperation.RequestDropCorrection(Guid.NewGuid(), vault, original, "Hatalı sayım", By(Maker), Now).Value;
        Assert.Equal(original.Id, correction.Table!.ReversesId);
        Assert.Equal(FourEyesDecision.SameUser, correction.Decide(vault, null, true, Policy, By(Maker), Now).Error);
        Assert.True(correction.Decide(vault, null, true, Policy, By(Checker), Now).IsSuccess);
        Assert.Equal(0m, vault.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(original.Entries.Sum(e => e.Amount), correction.Entries.Sum(e => e.Amount));
        Assert.All(correction.Entries, e => Assert.Contains(original.Entries, o => o.Account == e.Account && o.Amount == -e.Amount));
    }

    [Fact]
    public void Drop_correction_fails_when_the_cash_has_already_left_the_vault()
    {
        var vault = Vault.Empty(Tenant);
        var original = Drop(vault, 5_000m, 5_000m);
        original.Decide(vault, null, true, Policy, By(Checker), Now);
        VaultOperationTests.Approved(vault, VaultOperationKind.ExternalOut, null, Line(Instrument.Cash, "TRY", 4_000m));

        Assert.Equal(FinanceErrors.InsufficientVault, VaultOperation.RequestDropCorrection(Guid.NewGuid(), vault, original, "x", By(Maker), Now).Error);
    }

    [Fact]
    public void Idempotent_comparison_detects_same_and_different_requests()
    {
        var vault = Vault.Empty(Tenant);
        var op = Drop(vault, 1_000m, 900m, Guid.Empty);
        Assert.True(op.IsSameTableRequest(VaultOperationKind.TableDrop, "bj-01", Guid.Empty, null, [Line(Instrument.Cash, "TRY", 1_000m)], [Line(Instrument.Cash, "TRY", 900m)], "Sayım"));
        Assert.False(op.IsSameTableRequest(VaultOperationKind.TableDrop, "bj-01", Guid.Empty, null, [Line(Instrument.Cash, "TRY", 1_001m)], [Line(Instrument.Cash, "TRY", 900m)], "Sayım"));
        Assert.False(op.IsSameTableRequest(VaultOperationKind.TableDrop, "bj-02", Guid.Empty, null, [Line(Instrument.Cash, "TRY", 1_000m)], [Line(Instrument.Cash, "TRY", 900m)], "Sayım"));
    }

    [Fact]
    public void Drop_session_closes_only_without_pending_entries_and_only_once()
    {
        var session = DropCountSession.Open(Guid.NewGuid(), Tenant, new DateOnly(2026, 12, 6), By(Maker), Now);
        Assert.Equal(FinanceErrors.DropEntriesPending, session.Close(1, By(Checker), Now).Error);
        Assert.True(session.Close(0, By(Checker), Now).IsSuccess);
        Assert.Equal(FinanceErrors.DropSessionClosed, session.Close(0, By(Checker), Now).Error);
        Assert.Equal(2, session.PendingChanges.Count);
    }
}
