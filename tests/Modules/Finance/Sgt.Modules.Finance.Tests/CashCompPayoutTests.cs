using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.CashComps;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 022 KK5 / Finans denetimi F1: nakit comp Finance'te bekleyen ödeme kaydı üretir (idempotent).</summary>
public sealed class CashCompPayoutTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    private readonly FakePayouts _payouts = new();
    private readonly FakeInbox _inbox = new();
    private readonly CountingUnitOfWork _unitOfWork = new();

    [Fact]
    public async Task Cash_comp_event_creates_one_pending_payout_with_rate_and_audit()
    {
        var e = Event();

        await Handler().Handle(e, default);

        var payout = Assert.Single(_payouts.Items);
        Assert.Equal((e.CompId, e.PlayerId, "Cashback"), (payout.CompId, payout.PlayerId, payout.Kind));
        Assert.Equal((250m, "EUR", 35m, 8_750m), (payout.Amount.Amount, payout.Amount.Currency, payout.TryRate, payout.TryAmount));
        Assert.Equal(e.Audit, payout.Audit);
        Assert.Equal(1, _unitOfWork.Commits);
    }

    [Fact]
    public async Task Same_event_or_same_comp_twice_creates_no_second_payout()
    {
        var e = Event();

        await Handler().Handle(e, default);
        await Handler().Handle(e, default); // aynı olay: inbox
        await Handler().Handle(e with { EventId = Guid.NewGuid() }, default); // aynı comp, farklı olay kimliği

        Assert.Single(_payouts.Items);
    }

    [Fact]
    public async Task Invalid_event_throws_so_outbox_retries_instead_of_losing_the_payout()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().Handle(Event() with { Currency = "JPY" }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().Handle(Event() with { Amount = 0m }, default));

        Assert.Empty(_payouts.Items);
    }

    [Theory]
    [InlineData("EUR", 14_000, 35, 1)] // TRY karşılığı eşiği atlatmak için küçültülmüş
    [InlineData("EUR", 100, 35, 3_501)] // kur x tutar ile uyuşmuyor
    [InlineData("TRY", 100, 1, 101)] // TRY için TryAmount == Amount
    [InlineData("TRY", 100, 2, 100)] // TRY için kur 1 olmalı
    public void Receive_rejects_try_amount_that_does_not_match_amount_times_rate(string currency, decimal amount, decimal rate, decimal tryAmount)
    {
        var result = CashCompPayout.Receive(Tenant, Guid.NewGuid(), Guid.NewGuid(), "Cash", amount, currency, rate, tryAmount, null,
            new AuditContext(UserId.New(), "HOST-1", ReasonCode.Of("COMP"), Guid.NewGuid()), Now, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(FinanceErrors.TryAmountMismatch, result.Error);
    }

    [Fact]
    public void Receive_accepts_rounded_amount_times_rate_with_away_from_zero()
    {
        var result = CashCompPayout.Receive(Tenant, Guid.NewGuid(), Guid.NewGuid(), "Cash", 10.01m, "EUR", 35.5m, 355.36m, null, // 355.355 -> 355.36
            new AuditContext(UserId.New(), "HOST-1", ReasonCode.Of("COMP"), Guid.NewGuid()), Now, Now);

        Assert.True(result.IsSuccess);
    }

    private CashCompGrantedHandler Handler() => new(_payouts, _inbox, _unitOfWork, new FixedClock());

    private static CashCompGrantedV1 Event() => new(
        Guid.NewGuid(), Guid.NewGuid(), Now, Tenant,
        new AuditContext(UserId.New(), "HOST-1", ReasonCode.Of("COMP"), Guid.NewGuid()),
        Guid.NewGuid(), Guid.NewGuid(), "Cashback", "EUR", 250m, 35m, 8_750m, null);

    internal sealed class FakePayouts : ICashCompPayoutRepository
    {
        public List<CashCompPayout> Items { get; } = [];

        public Task<bool> Exists(TenantId tenantId, Guid compId, CancellationToken ct) =>
            Task.FromResult(Items.Any(p => p.TenantId == tenantId && p.CompId == compId));

        public Task<CashCompPayout?> Get(TenantId tenantId, Guid compId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(p => p.TenantId == tenantId && p.CompId == compId));

        public void Add(CashCompPayout payout) => Items.Add(payout);
    }

    private sealed class FakeInbox : IFinanceInbox
    {
        private readonly HashSet<(Guid, string)> _seen = [];
        private readonly List<(Guid, string)> _pending = [];

        public Task<bool> AlreadyProcessed(Guid eventId, string handler, CancellationToken ct) => Task.FromResult(_seen.Contains((eventId, handler)));

        public void MarkProcessed(Guid eventId, string handler)
        {
            _seen.Add((eventId, handler));
            _pending.Add((eventId, handler));
        }
    }

    private sealed class CountingUnitOfWork : IFinanceUnitOfWork
    {
        public int Commits { get; private set; }

        public Task Commit(CancellationToken ct)
        {
            Commits++;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
