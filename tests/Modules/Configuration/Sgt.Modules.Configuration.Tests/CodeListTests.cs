using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Application.CodeLists;
using Sgt.Modules.Configuration.Application.Ports;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Configuration.Domain;

namespace Sgt.Modules.Configuration.Tests;

/// <summary>Ortak kod listeleri (Spec 072): tanım, düzenle, pasife al, idempotency, denetim, tenant kapsamı.</summary>
public sealed class CodeListTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeStore _store = new();
    private readonly FakeOutbox _outbox = new();
    private readonly FakeUow _uow = new();
    private readonly FakeClock _clock = new();

    private static AuditContext Audit() => new(UserId.New(), "T1", ReasonCode.Of("SETUP"), Guid.NewGuid());

    private Task<Result> Define(string list = "REASON_CODE", string code = "CASH_SHORT", string tr = "Kasa açığı", string en = "Cash shortage", int order = 10, TenantId? tenant = null) =>
        new DefineCodeEntryHandler(_store, _outbox, _uow, _clock).Handle(new DefineCodeEntryCommand(tenant ?? Tenant, list, code, tr, en, order, Audit()), default);

    [Fact]
    public async Task Define_stores_normalized_entry_and_publishes_audit_event()
    {
        var result = await Define(code: "cash_short");

        Assert.True(result.IsSuccess);
        var e = Assert.Single(_store.Items);
        Assert.Equal("CASH_SHORT", e.Code);
        Assert.True(e.IsActive);
        var ev = Assert.IsType<CodeListEntryChangedV1>(Assert.Single(_outbox.Events));
        Assert.Equal("Defined", ev.Change);
        Assert.Equal("REASON_CODE", ev.List);
        Assert.NotEqual(Guid.Empty, ev.Audit.CorrelationId);
    }

    [Theory]
    [InlineData("UNKNOWN", "ABC", "a", "b", 1)]
    [InlineData("REASON_CODE", "a", "a", "b", 1)]
    [InlineData("REASON_CODE", "has space", "a", "b", 1)]
    [InlineData("REASON_CODE", "ABC", "", "b", 1)]
    [InlineData("REASON_CODE", "ABC", "a", "b", -1)]
    public async Task Invalid_input_is_rejected(string list, string code, string tr, string en, int order)
    {
        var result = await Define(list, code, tr, en, order);

        Assert.True(result.IsFailure);
        Assert.Empty(_store.Items);
        Assert.Empty(_outbox.Events);
    }

    [Fact]
    public async Task Same_definition_twice_is_idempotent_but_different_content_conflicts()
    {
        await Define();

        var again = await Define();
        var different = await Define(tr: "Başka ad");

        Assert.True(again.IsSuccess);
        Assert.Single(_outbox.Events);
        Assert.Equal(ConfigurationErrors.CodeEntryExists, different.Error);
    }

    [Fact]
    public async Task Concurrent_insert_is_reported_as_conflict()
    {
        _uow.Throw = true;

        Assert.Equal(ConfigurationErrors.CodeEntryExists, (await Define()).Error);
    }

    [Fact]
    public async Task Edit_changes_names_keeps_code_and_noop_writes_no_event()
    {
        await Define();
        var handler = new EditCodeEntryHandler(_store, _outbox, _uow, _clock);

        var edit = await handler.Handle(new EditCodeEntryCommand(Tenant, "reason_code", "cash_short", "Kasa eksiği", "Cash short", 5, Audit()), default);
        var noop = await handler.Handle(new EditCodeEntryCommand(Tenant, "REASON_CODE", "CASH_SHORT", "Kasa eksiği", "Cash short", 5, Audit()), default);

        Assert.True(edit.IsSuccess && noop.IsSuccess);
        Assert.Equal("Kasa eksiği", _store.Items.Single().NameTr);
        Assert.Equal(2, _outbox.Events.Count); // Defined + Edited
        Assert.Equal("Edited", ((CodeListEntryChangedV1)_outbox.Events[1]).Change);
    }

    [Fact]
    public async Task Edit_unknown_entry_is_not_found_and_other_tenant_cannot_see_it()
    {
        await Define();
        var handler = new EditCodeEntryHandler(_store, _outbox, _uow, _clock);

        var missing = await handler.Handle(new EditCodeEntryCommand(Tenant, "REASON_CODE", "NOPE", "a", "b", 1, Audit()), default);
        var otherTenant = await handler.Handle(new EditCodeEntryCommand(new TenantId(Guid.NewGuid()), "REASON_CODE", "CASH_SHORT", "a", "b", 1, Audit()), default);

        Assert.Equal(ConfigurationErrors.CodeEntryNotFound, missing.Error);
        Assert.Equal(ConfigurationErrors.CodeEntryNotFound, otherTenant.Error);
    }

    [Fact]
    public async Task Deactivate_hides_entry_from_active_query_and_activate_restores_it()
    {
        await Define();
        await Define(code: "OTHER", tr: "Diğer", en: "Other", order: 20);
        var set = new SetCodeEntryActiveHandler(_store, _outbox, _uow, _clock);
        var query = new CodeListQuery(_store);

        var off = await set.Handle(new SetCodeEntryActiveCommand(Tenant, "REASON_CODE", "CASH_SHORT", false, Audit()), default);
        var offAgain = await set.Handle(new SetCodeEntryActiveCommand(Tenant, "REASON_CODE", "CASH_SHORT", false, Audit()), default);

        Assert.True(off.IsSuccess && offAgain.IsSuccess);
        Assert.Equal(["OTHER"], (await query.Active(Tenant, "REASON_CODE", default)).Select(x => x.Code));
        Assert.False(await query.IsActive(Tenant, "REASON_CODE", "CASH_SHORT", default));
        Assert.Equal(3, _outbox.Events.Count); // 2 tanım + 1 pasife alma (tekrar etkisiz)

        await set.Handle(new SetCodeEntryActiveCommand(Tenant, "REASON_CODE", "CASH_SHORT", true, Audit()), default);
        Assert.Equal(["CASH_SHORT", "OTHER"], (await query.Active(Tenant, "REASON_CODE", default)).Select(x => x.Code));
    }

    [Fact]
    public async Task List_is_sorted_and_includes_inactive_only_when_asked()
    {
        await Define(code: "BB", tr: "b", en: "b", order: 2);
        await Define(code: "AA", tr: "a", en: "a", order: 1);
        await new SetCodeEntryActiveHandler(_store, _outbox, _uow, _clock).Handle(new SetCodeEntryActiveCommand(Tenant, "REASON_CODE", "AA", false, Audit()), default);
        var list = new ListCodeEntriesHandler(_store);

        var active = await list.Handle(new ListCodeEntriesQuery(Tenant, "reason_code", false), default);
        var all = await list.Handle(new ListCodeEntriesQuery(Tenant, "REASON_CODE", true), default);
        var unknown = await list.Handle(new ListCodeEntriesQuery(Tenant, "NOPE", false), default);

        Assert.Equal(["BB"], active.Value.Select(x => x.Code));
        Assert.Equal(["AA", "BB"], all.Value.Select(x => x.Code));
        Assert.Equal(ConfigurationErrors.UnknownCodeList, unknown.Error);
    }

    private sealed class FakeStore : ICodeListStore
    {
        public List<CodeListEntry> Items { get; } = [];

        public Task<CodeListEntry?> Get(TenantId tenantId, string list, string code, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(e => e.TenantId == tenantId && e.List == list && e.Code == code));

        public Task<IReadOnlyList<CodeListEntry>> List(TenantId tenantId, string list, bool includeInactive, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CodeListEntry>>(Items.Where(e => e.TenantId == tenantId && e.List == list && (includeInactive || e.IsActive)).OrderBy(e => e.SortOrder).ThenBy(e => e.Code).ToList());

        public void Add(CodeListEntry entry) => Items.Add(entry);

        public void Update(CodeListEntry entry)
        {
        }
    }

    private sealed class FakeOutbox : IConfigurationOutbox
    {
        public List<IIntegrationEvent> Events { get; } = [];

        public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
    }

    private sealed class FakeUow : IConfigurationUnitOfWork
    {
        public bool Throw { get; set; }

        public Task Commit(CancellationToken ct) => Throw ? throw new ConcurrencyConflictException("x") : Task.CompletedTask;
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow => T0;
    }
}
