using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Tests;

public sealed class OfficialSettingsTests
{
    private static AuditContext Ctx(UserId u) => new(u, "PC", ReasonCode.Of("OFFICIAL"), Guid.NewGuid());

    [Fact]
    public void Default_is_disabled_without_thresholds()
    {
        Assert.False(OfficialReportSettings.Default.Enabled);
        Assert.Empty(OfficialReportSettings.Default.Thresholds);
        Assert.Null(OfficialReportSettings.Default.TaxPercent);
    }

    [Theory]
    [InlineData("TRY", -1, null)]
    [InlineData("TRY", 0, null)]
    [InlineData("TRY", 10.005, null)]
    [InlineData("TRY", 1_000_000_001, null)]
    [InlineData("JPY", 5, null)]
    [InlineData("TRY", 5, -0.01)]
    [InlineData("TRY", 5, 100.01)]
    public void Invalid_values_are_rejected(string currency, double threshold, double? tax) =>
        Assert.True(OfficialReportSettings.Create(true, new Dictionary<string, decimal?> { [currency] = (decimal)threshold }, tax is { } t ? (decimal)t : null, null).IsFailure);

    [Fact]
    public void Valid_values_normalize_and_null_thresholds_mean_not_monitored()
    {
        var s = OfficialReportSettings.Create(true, new Dictionary<string, decimal?> { ["try"] = 10_000m, ["EUR"] = null }, 5.5m, "  TR-1 ").Value;
        Assert.Equal(10_000m, s.Thresholds["TRY"]);
        Assert.False(s.Thresholds.ContainsKey("EUR"));
        Assert.Equal("TR-1", s.TaxNumber);
        Assert.True(OfficialReportSettings.Create(true, null, 0m, null).IsSuccess);
        Assert.True(OfficialReportSettings.Create(true, null, 100m, null).IsSuccess);
    }

    [Fact]
    public void Proposer_cannot_decide_and_decision_is_single_shot()
    {
        var a = UserId.New();
        var b = UserId.New();
        var p = OfficialSettingsProposal.Propose(Guid.NewGuid(), new TenantId(Guid.NewGuid()), OfficialReportSettings.Default, Ctx(a), DateTimeOffset.UtcNow);
        Assert.Equal(FourEyesDecision.SameUser, p.Decide(true, Ctx(a), DateTimeOffset.UtcNow).Error);
        Assert.True(p.Decide(true, Ctx(b), DateTimeOffset.UtcNow).IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, p.Decide(false, Ctx(b), DateTimeOffset.UtcNow).Error);
    }
}
