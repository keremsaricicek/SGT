using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Spec 054 KK1: misafir anonimleştirme dört gözlü, geri döndürülemez; kimlik ve oyuncu bağı kalır.</summary>
public sealed class GuestAnonymizationTests
{
    private sealed class FakeRequests : Sgt.Modules.Hotel.Application.Ports.IGuestAnonymizationRepository
    {
        public Dictionary<Guid, GuestAnonymization> Items { get; } = [];

        public Task<GuestAnonymization?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(id));

        public Task<bool> HasPending(TenantId tenantId, Guid guestId, CancellationToken ct) =>
            Task.FromResult(Items.Values.Any(r => r.GuestId == guestId && r.Decision.Status == DecisionStatus.Pending));

        public void Add(GuestAnonymization request) => Items[request.Id] = request;

        public Task<IReadOnlyList<GuestAnonymization>> ListForGuest(TenantId tenantId, Guid guestId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GuestAnonymization>>(Items.Values.Where(r => r.GuestId == guestId).ToList());
    }

    private readonly FakeGuests _guests = new();
    private readonly FakeRequests _requests = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FixedClock _clock = new();

    private Guest NewGuest()
    {
        var guest = Guest.Register(Guid.NewGuid(), T.Tenant, "Ayşe", "Yılmaz", "TR", new DateOnly(1980, 1, 2), "Passport", "P1234567", "+905551112233", T.Today, T.Audit(), T.Now).Value;
        guest.LinkPlayer(Guid.NewGuid(), T.Audit(), T.Now);
        _guests.Add(guest);
        return guest;
    }

    private Task<Result<Guid>> Request(Guid guest, Guid? id = null, UserId? actor = null) =>
        new RequestGuestAnonymizationHandler(_guests, _requests, _clock, _uow).Handle(new RequestGuestAnonymizationCommand(T.Tenant, guest, id ?? Guid.NewGuid(), T.Audit(actor)), default);

    private Task<Result> Decide(Guid guest, Guid request, bool approve, UserId? actor = null) =>
        new DecideGuestAnonymizationHandler(_guests, _requests, _clock, _uow).Handle(new DecideGuestAnonymizationCommand(T.Tenant, guest, request, approve, T.Audit(actor)), default);

    [Fact]
    public async Task Requester_cannot_approve_and_nothing_changes_until_another_user_approves()
    {
        var guest = NewGuest();
        var requester = UserId.New();
        var id = (await Request(guest.Id, actor: requester)).Value;

        var self = await Decide(guest.Id, id, true, requester);

        Assert.True(self.IsFailure);
        Assert.Equal("Ayşe", guest.FirstName);
        Assert.False(guest.IsAnonymized);
    }

    [Fact]
    public async Task Approval_replaces_personal_fields_irreversibly_and_keeps_identity_and_player_link()
    {
        var guest = NewGuest();
        var player = guest.PlayerId;
        var id = (await Request(guest.Id)).Value;

        var approved = await Decide(guest.Id, id, true);
        var again = await Decide(guest.Id, id, true);
        var second = await Request(guest.Id);

        Assert.True(approved.IsSuccess);
        Assert.True(again.IsFailure);
        Assert.Equal(HotelErrors.GuestAlreadyAnonymized, second.Error);
        Assert.Equal("ANON", guest.FirstName);
        Assert.StartsWith("ANON-", guest.LastName, StringComparison.Ordinal);
        Assert.StartsWith("ANON-", guest.DocumentNumber, StringComparison.Ordinal);
        Assert.Null(guest.BirthDate);
        Assert.Null(guest.Phone);
        Assert.Equal(player, guest.PlayerId);
        Assert.DoesNotContain("Yılmaz", guest.LastName, StringComparison.Ordinal);
        Assert.Contains(guest.PendingChanges, c => c.Kind == "GuestAnonymized");
        Assert.True(guest.Anonymize(T.Audit(), T.Now).IsSuccess); // tekrar etkisiz
    }

    [Fact]
    public async Task Request_is_idempotent_one_pending_per_guest_and_rejection_changes_nothing()
    {
        var guest = NewGuest();
        var id = Guid.NewGuid();

        var first = await Request(guest.Id, id);
        var same = await Request(guest.Id, id);
        var other = await Request(guest.Id);
        var mismatch = await Request(NewGuest().Id, id);
        var rejected = await Decide(guest.Id, id, false);

        Assert.Equal(id, first.Value);
        Assert.Equal(id, same.Value);
        Assert.Equal(HotelErrors.AnonymizationExists, other.Error);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, mismatch.Error);
        Assert.True(rejected.IsSuccess);
        Assert.False(guest.IsAnonymized);
        Assert.True((await Request(guest.Id)).IsSuccess);
    }

    [Fact]
    public async Task Unknown_guest_or_wrong_guest_on_decision_is_not_found()
    {
        var guest = NewGuest();
        var id = (await Request(guest.Id)).Value;

        Assert.Equal(HotelErrors.GuestNotFound, (await Request(Guid.NewGuid())).Error);
        Assert.Equal(HotelErrors.AnonymizationNotFound, (await Decide(Guid.NewGuid(), id, true)).Error);
    }
}
