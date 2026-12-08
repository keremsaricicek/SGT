using Sgt.BuildingBlocks;
using Sgt.Modules.Notifications.Application.Feed;
using Sgt.Modules.Notifications.Application.Intake;
using Sgt.Modules.Notifications.Application.Ports;
using Sgt.Modules.Notifications.Contracts;
using Sgt.Modules.Notifications.Domain;

namespace Sgt.Modules.Notifications.Tests;

internal sealed class FakeStore : INotificationStore
{
    public List<Notification> Items { get; } = [];

    public HashSet<(Guid Id, Guid User)> Reads { get; } = [];

    public Task<Notification?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(n => n.TenantId == tenantId && n.Id == id));

    public Task<Notification?> FindBySource(TenantId tenantId, string kind, string sourceKey, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(n => n.TenantId == tenantId && n.Kind == kind && n.SourceKey == sourceKey));

    public void Add(Notification notification) => Items.Add(notification);

    public Task<IReadOnlyList<string>> TargetPermissions(TenantId tenantId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(Items.Where(n => n.TenantId == tenantId && n.TargetPermission != null).Select(n => n.TargetPermission!).Distinct().ToList());

    private IEnumerable<Notification> Visible(TenantId t, UserId u, IReadOnlyCollection<string> p) =>
        Items.Where(n => n.TenantId == t && (n.TargetUser == u || (n.TargetUser is null && (n.TargetPermission is null || p.Contains(n.TargetPermission)))));

    public Task<IReadOnlyList<FeedItem>> Feed(TenantId tenantId, FeedFilter f, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<FeedItem>>(Visible(tenantId, f.User, f.GrantedPermissions)
            .Where(n => !f.UnreadOnly || !Reads.Contains((n.Id, f.User.Value)))
            .OrderByDescending(n => n.CreatedAt).Take(f.Take).Select(n => new FeedItem(n, Reads.Contains((n.Id, f.User.Value)))).ToList());

    public Task<int> UnreadCount(TenantId tenantId, UserId user, IReadOnlyCollection<string> p, CancellationToken ct) =>
        Task.FromResult(Visible(tenantId, user, p).Count(n => !Reads.Contains((n.Id, user.Value))));

    public Task<bool> IsRead(TenantId tenantId, Guid notificationId, UserId user, CancellationToken ct) => Task.FromResult(Reads.Contains((notificationId, user.Value)));

    public void MarkRead(TenantId tenantId, Guid notificationId, UserId user, DateTimeOffset at) => Reads.Add((notificationId, user.Value));
}

internal sealed class FakeInbox : INotificationInbox
{
    private readonly HashSet<(Guid, string)> _done = [];

    public Task<bool> AlreadyProcessed(Guid eventId, string handler, CancellationToken ct) => Task.FromResult(_done.Contains((eventId, handler)));

    public void MarkProcessed(Guid eventId, string handler) => _done.Add((eventId, handler));
}

internal sealed class FakeOutbox : INotificationOutbox
{
    public List<IIntegrationEvent> Events { get; } = [];

    public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
}

internal sealed class FakeUow : INotificationUnitOfWork
{
    public Task Commit(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
}

internal sealed class FakePermissions : IPermissionChecker
{
    public HashSet<(Guid User, string Permission)> Granted { get; } = [];

    public Task<bool> HasPermission(TenantId tenantId, UserId userId, string permission, CancellationToken ct) => Task.FromResult(Granted.Contains((userId.Value, permission)));
}

/// <summary>Bildirim merkezi (Spec 076).</summary>
public sealed class NotificationTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));

    private readonly FakeStore _store = new();
    private readonly FakeInbox _inbox = new();
    private readonly FakeOutbox _outbox = new();
    private readonly FakeUow _uow = new();
    private readonly FakeClock _clock = new();
    private readonly FakePermissions _perms = new();

    private NotificationIntake Intake => new(_store, _inbox, _uow, _clock);

    private VisibilityResolver Visibility => new(_store, _perms);

    private static NotificationRequestedV1 Request(string key = "k1", Guid? user = null, string? perm = null, string title = "Başlık", Guid? eventId = null) =>
        new(eventId ?? Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, Tenant, NotificationKinds.ApprovalPending, "Warning", title, "Gövde", user, perm, key);

    [Fact]
    public void Domain_kind_set_matches_contract_kinds() =>
        Assert.Equal(NotificationKinds.All.OrderBy(x => x), NotificationKindSet.All.OrderBy(x => x));

    [Fact]
    public async Task Same_event_or_same_source_key_creates_one_notification()
    {
        var e = Request();
        await Intake.Accept(e, "H", default);
        await Intake.Accept(e, "H", default);
        await Intake.Accept(Request(), "H", default);

        Assert.Single(_store.Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    public async Task Invalid_content_throws_so_outbox_retries(string title)
    {
        var e = title == "x" ? Request(title: new string('a', 121)) : Request(title: title);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Intake.Accept(e, "H", default));
        Assert.Empty(_store.Items);
    }

    [Fact]
    public void User_and_permission_target_together_is_invalid() =>
        Assert.True(Notification.Create(Guid.NewGuid(), Tenant, "SYSTEM", "Info", "t", "b", Guid.NewGuid(), "a.b:c", "k", DateTimeOffset.UtcNow).IsFailure);

    [Fact]
    public async Task Feed_shows_own_permission_matched_and_general_only()
    {
        var me = UserId.New();
        var other = UserId.New();
        _perms.Granted.Add((me.Value, "loyalty.comp:approve"));
        await Intake.Accept(Request("a", user: me.Value), "H", default);
        await Intake.Accept(Request("b", user: other.Value), "H", default);
        await Intake.Accept(Request("c", perm: "loyalty.comp:approve"), "H", default);
        await Intake.Accept(Request("d", perm: "finance.cage:approve"), "H", default);
        await Intake.Accept(Request("e"), "H", default);

        var page = await new ListNotificationsHandler(_store, Visibility).Handle(new ListNotificationsQuery(Tenant, me, false, null, null, 50), default);
        var count = await new UnreadCountHandler(_store, Visibility).Handle(new UnreadCountQuery(Tenant, me), default);

        Assert.Equal(3, page.Items.Count);
        Assert.Equal(3, count);
    }

    [Fact]
    public async Task Mark_read_is_per_user_idempotent_and_hides_foreign_notifications()
    {
        var me = UserId.New();
        var other = UserId.New();
        await Intake.Accept(Request("a", user: other.Value), "H", default);
        await Intake.Accept(Request("b"), "H", default);
        var general = _store.Items.Single(n => n.SourceKey == "b");
        var foreign = _store.Items.Single(n => n.SourceKey == "a");
        var mark = new MarkReadHandler(_store, Visibility, _uow, _clock);

        Assert.True((await mark.Handle(new MarkReadCommand(Tenant, me, general.Id), default)).IsSuccess);
        Assert.True((await mark.Handle(new MarkReadCommand(Tenant, me, general.Id), default)).IsSuccess);
        var denied = await mark.Handle(new MarkReadCommand(Tenant, me, foreign.Id), default);

        Assert.Equal(NotificationErrors.NotFound, denied.Error);
        Assert.Single(_store.Reads);
        Assert.Equal(0, await new UnreadCountHandler(_store, Visibility).Handle(new UnreadCountQuery(Tenant, me), default));
        Assert.Equal(2, await new UnreadCountHandler(_store, Visibility).Handle(new UnreadCountQuery(Tenant, other), default));
    }

    [Fact]
    public async Task Mark_all_read_marks_visible_unread()
    {
        var me = UserId.New();
        await Intake.Accept(Request("a"), "H", default);
        await Intake.Accept(Request("b", user: me.Value), "H", default);

        var result = await new MarkAllReadHandler(_store, Visibility, _uow, _clock).Handle(new MarkAllReadCommand(Tenant, me), default);

        Assert.Equal(2, result.Value);
    }

    [Fact]
    public async Task Other_tenant_sees_nothing()
    {
        await Intake.Accept(Request("a"), "H", default);

        var count = await new UnreadCountHandler(_store, Visibility).Handle(new UnreadCountQuery(new TenantId(Guid.NewGuid()), UserId.New()), default);

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Announcement_is_idempotent_audited_and_validated()
    {
        var h = new AnnounceHandler(_store, _outbox, _uow, _clock);
        var audit = new AuditContext(UserId.New(), "T1", ReasonCode.Of("INFO"), Guid.NewGuid());
        var id = Guid.NewGuid();

        var first = await h.Handle(new AnnounceCommand(Tenant, id, "Info", "Duyuru", "Metin", audit), default);
        var again = await h.Handle(new AnnounceCommand(Tenant, id, "Info", "Duyuru", "Metin", audit), default);
        var diff = await h.Handle(new AnnounceCommand(Tenant, id, "Info", "Başka", "Metin", audit), default);
        var bad = await h.Handle(new AnnounceCommand(Tenant, Guid.NewGuid(), "Info", new string('a', 121), "Metin", audit), default);

        Assert.Equal(id, first.Value);
        Assert.True(again.IsSuccess);
        Assert.Equal(NotificationErrors.DuplicateMismatch, diff.Error);
        Assert.True(bad.IsFailure);
        Assert.Single(_store.Items);
        Assert.Single(_outbox.Events);
    }

    [Fact]
    public async Task Event_mappers_create_notifications_for_pending_comp_and_variance()
    {
        var audit = new AuditContext(UserId.New(), "T", ReasonCode.Of("X"), Guid.NewGuid());
        await new CompPendingConsumer(Intake).Handle(
            new Modules.Loyalty.Contracts.DirectCompChangedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, Tenant, audit, Guid.NewGuid(), Guid.NewGuid(), "PendingApproval", "Food", "TRY", 900m, 1m, 900m), default);
        await new CompPendingConsumer(Intake).Handle(
            new Modules.Loyalty.Contracts.DirectCompChangedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, Tenant, audit, Guid.NewGuid(), Guid.NewGuid(), "Granted", "Food", "TRY", 9m, 1m, 9m), default);
        await new DropVarianceConsumer(Intake).Handle(
            new Modules.Slot.Contracts.SlotDropCountedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, Tenant, audit, Guid.NewGuid(), "SS-1", "TRY", 100m, 80m, 20m, true, null), default);

        Assert.Equal(2, _store.Items.Count);
        Assert.Contains(_store.Items, n => n.Kind == NotificationKinds.ApprovalPending && n.TargetPermission == "loyalty.comp:approve");
        Assert.Contains(_store.Items, n => n.Kind == NotificationKinds.CountVariance);
    }
}
