using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Domain;
using Sgt.Modules.HumanResources.Contracts;

namespace Sgt.Modules.Accounting.Tests;

/// <summary>Denetim 2026-12-05: bordro ödemesi, personel avansı ve bahşiş dağıtımı otomatik yevmiyeye düşer; eşleme yoksa askıya; tekrar çift kayıt üretmez.</summary>
public sealed class HrPostingTests
{
    private static PayrollPaidV1 Payroll(Guid run, string currency = "TRY", decimal net = 8_000m) =>
        new(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), run, 2026, 11,
            [new PayrollTotalDto(currency, 2, 10_000m, 500m, 100m, 1_000m, 50m, 1_000m, 550m, 1_200m, net)]);

    [Fact]
    public async Task Paid_payroll_posts_one_journal_per_fact_and_a_replay_with_a_new_event_id_posts_nothing_more()
    {
        var w = new World();
        foreach (var key in new[] { "payroll.salary_expense", "payroll.employer_social", "payroll.withholdings", "payroll.tronc_paid", "payroll.advance_recovery", "payroll.other_deduction", "payroll.net_paid" })
        {
            await w.Approve(key, "770", "391");
        }

        var run = Guid.NewGuid();
        var consumer = new PayrollPaidPostingConsumer(w.Auto, w.Inbox, w.Uow);
        await consumer.Handle(Payroll(run), default);
        await consumer.Handle(Payroll(run), default); // farklı olay kimliği, aynı koşu

        Assert.Equal(7, w.Journals.Items.Count);
        Assert.Empty(w.Suspense.Items);
        Assert.Contains(w.Journals.Items.Values, j => j.Lines.Any(l => l.Amount == 10_500m)); // brüt + mesai
        Assert.Contains(w.Journals.Items.Values, j => j.Lines.Any(l => l.Amount == 1_550m)); // vergi + işçi SGK
        Assert.Contains(w.Journals.Items.Values, j => j.Lines.Any(l => l.Amount == 8_000m)); // net
    }

    [Fact]
    public async Task Without_mappings_every_fact_goes_to_suspense_not_lost()
    {
        var w = new World();

        await new PayrollPaidPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(Payroll(Guid.NewGuid()), default);
        await new StaffAdvancePostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(new StaffAdvanceApprovedV1(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), "E1", "TRY", 500m, 2), default);
        await new TroncPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(new TroncDistributedV1(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), T.Today, "TRY", 90m, 3), default);

        Assert.Empty(w.Journals.Items);
        Assert.All(w.Suspense.Items.Values, s => Assert.Equal(SuspenseReason.Unmapped, s.Reason));
        Assert.Equal(9, w.Suspense.Items.Count); // 7 bordro + avans + bahşiş
    }

    [Fact]
    public async Task Advance_and_tronc_post_once_even_when_redelivered_with_new_event_ids()
    {
        var w = new World();
        await w.Approve("staff_advance.approved", "120", "100");
        await w.Approve("tronc.distributed", "100", "391");
        var advance = Guid.NewGuid();
        var pool = Guid.NewGuid();
        for (var i = 0; i < 2; i++)
        {
            await new StaffAdvancePostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(new StaffAdvanceApprovedV1(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), advance, "E1", "TRY", 500m, 2), default);
            await new TroncPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(new TroncDistributedV1(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), pool, T.Today, "TRY", 90m, 3), default);
        }

        Assert.Equal(2, w.Journals.Items.Count);
    }

    [Theory]
    [InlineData("JPY", 100)]
    [InlineData("EURO", 100)]
    [InlineData("", 100)]
    public async Task Malformed_events_are_suspended_never_thrown(string currency, int net)
    {
        var w = new World();
        await w.Approve("payroll.net_paid", "770", "391");

        await new PayrollPaidPostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(Payroll(Guid.NewGuid(), currency, net), default);
        await new StaffAdvancePostingConsumer(w.Auto, w.Inbox, w.Uow).Handle(new StaffAdvanceApprovedV1(Guid.NewGuid(), Guid.NewGuid(), T.Now, T.Tenant, T.Audit(), Guid.NewGuid(), "E1", currency, -5m, 1), default);

        Assert.Empty(w.Journals.Items);
        Assert.NotEmpty(w.Suspense.Items);
    }
}
