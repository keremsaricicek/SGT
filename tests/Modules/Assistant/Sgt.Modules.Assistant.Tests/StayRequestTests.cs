using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Stays;
using Sgt.Modules.Assistant.Contracts;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Tests;

/// <summary>Spec 050: mobil talep-onay akışı (marketing → müdür → PR iş listesi).</summary>
public sealed class StayRequestTests
{
    private static CreateStayRequestCommand Command(World w, Guid player, Guid? id = null, int guests = 2, string checkIn = "2026-12-20", string checkOut = "2026-12-22") =>
        new(World.Tenant, id ?? Guid.NewGuid(), player, DateOnly.Parse(checkIn, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(checkOut, System.Globalization.CultureInfo.InvariantCulture), guests, "VIP konuk", false, World.Audit(w.Alice));

    [Fact]
    public async Task KK1_validates_dates_guests_and_note()
    {
        var w = new World();
        var player = w.NewPlayer();
        var create = w.CreateStay;

        Assert.Equal(AssistantErrors.InvalidStay, (await create.Handle(Command(w, player, checkOut: "2026-12-20"), default)).Error);
        Assert.Equal(AssistantErrors.InvalidStay, (await create.Handle(Command(w, player, checkIn: "2026-12-03", checkOut: "2026-12-05"), default)).Error);
        Assert.Equal(AssistantErrors.InvalidStay, (await create.Handle(Command(w, player, checkOut: "2027-02-01"), default)).Error);
        Assert.Equal(AssistantErrors.InvalidStay, (await create.Handle(Command(w, player, guests: 0), default)).Error);
        Assert.Equal(AssistantErrors.InvalidStay, (await create.Handle(Command(w, player, guests: 11), default)).Error);
        Assert.Equal(AssistantErrors.InvalidStay, (await create.Handle(Command(w, player) with { Note = new string('n', 201) }, default)).Error);
        Assert.Equal(AssistantErrors.PlayerNotFound, (await create.Handle(Command(w, Guid.NewGuid()), default)).Error);
        Assert.True((await create.Handle(Command(w, player), default)).IsSuccess);
    }

    [Fact]
    public async Task KK1_same_request_id_is_idempotent_and_different_payload_conflicts()
    {
        var w = new World();
        var player = w.NewPlayer();
        var id = Guid.NewGuid();

        var first = await w.CreateStay.Handle(Command(w, player, id), default);
        var again = await w.CreateStay.Handle(Command(w, player, id), default);
        var different = await w.CreateStay.Handle(Command(w, player, id, guests: 3), default);

        Assert.Equal(first.Value, again.Value);
        Assert.Equal(AssistantErrors.DuplicateKeyMismatch, different.Error);
        Assert.Single(w.Stays.Items);
        Assert.Single(w.Outbox.Events.OfType<StayRequestChangedV1>());
    }

    [Fact]
    public async Task KK2_restricted_player_blocks_request_and_approval()
    {
        var w = new World();
        var restricted = w.NewPlayer(restricted: true);
        Assert.Equal(AssistantErrors.PlayerRestricted, (await w.CreateStay.Handle(Command(w, restricted), default)).Error);

        var player = w.NewPlayer();
        var id = (await w.CreateStay.Handle(Command(w, player), default)).Value;
        w.Players.Players[player] = w.Players.Players[player] with { IsRestricted = true };
        var decide = new DecideStayRequestHandler(w.Stays, w.Players, w.Outbox, w.Uow, w.Clock);

        Assert.Equal(AssistantErrors.PlayerRestricted, (await decide.Handle(new DecideStayRequestCommand(World.Tenant, id, true, World.Audit(w.Bob)), default)).Error);
        Assert.Empty(w.Stays.WorkItems);
    }

    [Fact]
    public async Task KK3_KK4_requester_cannot_approve_manager_approval_creates_work_item_and_hotel_event()
    {
        var w = new World();
        var player = w.NewPlayer();
        var id = (await w.CreateStay.Handle(Command(w, player), default)).Value;
        var decide = new DecideStayRequestHandler(w.Stays, w.Players, w.Outbox, w.Uow, w.Clock);

        Assert.Equal(FourEyesDecision.SameUser, (await decide.Handle(new DecideStayRequestCommand(World.Tenant, id, true, World.Audit(w.Alice)), default)).Error);
        Assert.Empty(w.Stays.WorkItems);

        var audit = World.Audit(w.Bob);
        Assert.True((await decide.Handle(new DecideStayRequestCommand(World.Tenant, id, true, audit), default)).IsSuccess);
        var item = Assert.Single(w.Stays.WorkItems);
        Assert.Equal((id, player, WorkItemStatus.Open), (item.SourceId, item.PlayerId, item.Status));
        var hotel = Assert.Single(w.Outbox.Events.OfType<StayRequestApprovedV1>());
        Assert.Equal((id, player, 2), (hotel.StayRequestId, hotel.PlayerId, hotel.Guests));
        var changed = w.Outbox.Events.OfType<StayRequestChangedV1>().Last();
        Assert.Equal(("Approved", w.Bob, audit.CorrelationId), (changed.Kind, changed.Audit.Actor, changed.Audit.CorrelationId));
        Assert.Equal(FourEyesDecision.AlreadyDecided, (await decide.Handle(new DecideStayRequestCommand(World.Tenant, id, false, World.Audit(w.Bob)), default)).Error);
    }

    [Fact]
    public async Task KK4_rejection_creates_no_work_item_and_no_hotel_event()
    {
        var w = new World();
        var id = (await w.CreateStay.Handle(Command(w, w.NewPlayer()), default)).Value;
        var decide = new DecideStayRequestHandler(w.Stays, w.Players, w.Outbox, w.Uow, w.Clock);

        Assert.True((await decide.Handle(new DecideStayRequestCommand(World.Tenant, id, false, World.Audit(w.Bob)), default)).IsSuccess);

        Assert.Empty(w.Stays.WorkItems);
        Assert.DoesNotContain(w.Outbox.Events, e => e is StayRequestApprovedV1);
        Assert.Equal("Rejected", w.Outbox.Events.OfType<StayRequestChangedV1>().Last().Kind);
    }

    [Fact]
    public void KK5_work_item_completes_only_once()
    {
        var w = new World();
        var stay = StayRequest.Open(Guid.NewGuid(), World.Tenant, Guid.NewGuid(), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 22), 2, null, World.Audit(w.Alice), World.Now, new DateOnly(2026, 12, 4), false).Value;
        var item = WorkItem.ForApprovedStay(stay, World.Now);

        Assert.True(item.Complete(w.Bob, World.Now).IsSuccess);
        Assert.Equal(AssistantErrors.WorkItemAlreadyDone, item.Complete(w.Bob, World.Now).Error);
    }
}
