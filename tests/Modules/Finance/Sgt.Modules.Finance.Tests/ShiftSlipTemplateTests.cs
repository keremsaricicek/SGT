using Sgt.BuildingBlocks.Printing;
using Sgt.Modules.Finance.Application.Cage;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Kasa vardiya fişi şablonu (Spec 070).</summary>
public sealed class ShiftSlipTemplateTests
{
    private static readonly DateTimeOffset Opened = new(2026, 12, 7, 6, 0, 0, TimeSpan.Zero);

    private static ShiftSummary Summary(bool closed) => new(
        Guid.Parse("11111111-2222-3333-4444-555555555555"), Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"), "KASA-1", Opened, closed ? Opened.AddHours(8) : null,
        closed ? "Gün sonu" : null,
        [new BalanceView("Cash", "TRY", 11_000m), new BalanceView("Chips", "TRY", 49_000m)],
        [],
        closed ? [new ClosingCountView("Cash", "TRY", 11_000m, 10_990m, -10m)] : []);

    [Fact]
    public void Open_shift_slip_lists_expected_balances_and_signature_lines()
    {
        var doc = ShiftSlipTemplate.Build(Summary(false), "tr");

        Assert.Equal("KASA VARDİYA FİŞİ", doc.Title);
        Assert.Equal(PrintPaper.Slip, doc.Paper);
        Assert.Equal("Beklenen bakiyeler", doc.Tables[0].Title);
        Assert.Equal(2, doc.Tables[0].Rows.Count);
        Assert.Contains(doc.Header, f => f.Label == "Kapanış" && f.Value == "Açık");
        Assert.Equal(2, doc.Footer.Count);
    }

    [Fact]
    public void Closed_shift_slip_shows_variance_and_en_locale()
    {
        var doc = ShiftSlipTemplate.Build(Summary(true), "en");

        Assert.Equal("CAGE SHIFT SLIP", doc.Title);
        Assert.Equal(["Cash TRY", "11,000.00", "10,990.00", "-10.00"], doc.Tables[0].Rows[0]);
        Assert.DoesNotContain(doc.Header, f => f.Value.Contains("aaaaaaaa-bbbb", StringComparison.Ordinal)); // tam kimlik basılmaz
    }
}
