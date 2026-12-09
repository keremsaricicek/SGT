using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Hotel.Application.FrontOffice;
using Sgt.Modules.Hotel.Application.Operations;

namespace Sgt.Modules.Hotel.Api;

/// <summary>Kind: None, Deposit, Card, Company. Depozitoda tutar &gt; 0 (brüt, rezervasyon para biriminde).</summary>
public sealed record SetGuaranteeRequest(string Kind, decimal DepositAmount, string ReasonCode);

/// <summary>NewReservationId idempotency anahtarı. Eski rezervasyon iptal olur, yenisi açılır ve eskiye bağlanır.</summary>
public sealed record ModifyReservationRequest(Guid NewReservationId, Guid RoomTypeId, DateOnly Arrival, DateOnly Departure, int Adults, Guid? RatePlanId, string ReasonCode);

public sealed record MultiRoomLineRequest(Guid ReservationId, Guid RoomTypeId, int Adults, Guid? RatePlanId);

/// <summary>GroupId idempotency anahtarı. 2-10 oda; GuaranteeKind boşsa garanti yok.</summary>
public sealed record CreateMultiRoomRequest(Guid GroupId, IReadOnlyList<MultiRoomLineRequest> Rooms, DateOnly Arrival, DateOnly Departure, Guid? GuestId, string? GuaranteeKind, decimal DepositAmount, string ReasonCode);

public sealed record MultiRoomResult(IReadOnlyList<Guid> ReservationIds);

/// <summary>ReservationId idempotency anahtarı. Bugün giriş; oda seçilir, rezervasyon ve giriş tek işlemde.</summary>
public sealed record WalkInRequest(Guid ReservationId, Guid RoomId, Guid GuestId, int Nights, int Adults, Guid? RatePlanId, string ReasonCode);

/// <summary>Upgrade=true farklı oda tipine geçiş. ExtraCharge &gt; 0 ise ExtraChargeEntryId (idempotency anahtarı) zorunlu; fark folioya yazılır.</summary>
public sealed record MoveRoomRequest(Guid ToRoomId, bool Upgrade, decimal ExtraCharge, Guid? ExtraChargeEntryId, string ReasonCode);

/// <summary>EntryId idempotency anahtarı. Type: Early veya Late. Tutar brüt.</summary>
public sealed record DepartureFeeRequest(Guid EntryId, string Type, decimal Amount, string ReasonCode);

/// <summary>KeyId idempotency anahtarı.</summary>
public sealed record IssueKeyRequest(Guid KeyId, string ReasonCode);

public sealed record BlockLineRequest(Guid RoomTypeId, int Rooms, decimal NightlyRate);

/// <summary>BlockId idempotency anahtarı ve ana folio kimliğidir.</summary>
public sealed record DefineGroupBlockRequest(
    Guid BlockId, string Code, string Name, DateOnly Arrival, DateOnly Departure, DateOnly CutOffDate, string Currency, IReadOnlyList<BlockLineRequest> Lines, string ReasonCode);

public sealed record PickupBlockRoomRequest(Guid ReservationId, Guid RoomTypeId, int Adults, Guid? GuestId, string ReasonCode);

/// <summary>TransferId idempotency anahtarı. FolioId boşsa üyenin ana folyosu.</summary>
public sealed record TransferToMasterRequest(Guid ReservationId, Guid EntryId, Guid TransferId, Guid? FolioId, string ReasonCode);

/// <summary>PaymentId idempotency anahtarı. Method: Cash, Card, BankTransfer.</summary>
public sealed record TakeGroupPaymentRequest(Guid PaymentId, string Method, decimal Amount, bool IsDeposit, string ReasonCode);

/// <summary>Cancel=true bloğu iptal eder. Etkin üye rezervasyon varken kapanmaz.</summary>
public sealed record CloseGroupBlockRequest(bool Cancel, string ReasonCode);

public sealed record PackageComponentRequest(string Kind, string Description, decimal AmountPerNight, decimal TaxRatePercent);

/// <summary>PackageId idempotency anahtarı. Tutarlar KDV dahil (brüt) gecelik.</summary>
public sealed record DefinePackageRequest(Guid PackageId, string Code, string Name, Guid RoomTypeId, decimal RoomAmountPerNight, IReadOnlyList<PackageComponentRequest> Components, string ReasonCode);

public sealed record PackageReservationRequest(Guid ReservationId, Guid PackageId, DateOnly Arrival, DateOnly Departure, int Adults, Guid? GuestId, string ReasonCode);

/// <summary>TaskId idempotency anahtarı. Kind: Cleaning, Inspection, Turndown, DeepClean. Notta kişisel/sağlık verisi yazılmaz.</summary>
public sealed record AssignTaskRequest(Guid TaskId, Guid RoomId, Guid AssignedTo, string Kind, string? Note, string ReasonCode);

public static partial class HotelEndpoints
{
    static partial void MapFrontOffice(RouteGroupBuilder api)
    {
        MapReservationChanges(api);
        MapStayChanges(api);
        MapKeys(api);
        MapGroups(api);
        MapPackages(api);
        MapTasks(api);
    }

    private static void MapReservationChanges(RouteGroupBuilder api)
    {
        api.MapPost("/reservations/{reservationId:guid}/guarantee", async (Guid reservationId, SetGuaranteeRequest b, IRequestContext r, ICommandHandler<SetGuaranteeCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new SetGuaranteeCommand(r.TenantId, reservationId, b.Kind, b.DepositAmount, a), ct)).ToHttp()))
            .RequirePermission("hotel.reservations:guarantee").ProducesNoContentCommand();

        api.MapGet("/reservations/{reservationId:guid}/extras", async (Guid reservationId, IRequestContext r, IQueryHandler<GetReservationLinksQuery, Result<ReservationExtrasView>> h, CancellationToken ct) =>
            (await h.Handle(new GetReservationLinksQuery(r.TenantId, reservationId), ct)).ToHttp(Results.Ok))
            .RequirePermission("hotel.reservations:view").Produces<ReservationExtrasView>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/reservations/{reservationId:guid}/modify", async (Guid reservationId, ModifyReservationRequest b, IRequestContext r, ICommandHandler<ModifyReservationCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new ModifyReservationCommand(r.TenantId, reservationId, b.NewReservationId, b.RoomTypeId, b.Arrival, b.Departure, b.Adults, b.RatePlanId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/reservations/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.reservations:modify").ProducesCreatedCommand();

        api.MapPost("/reservation-groups", async (CreateMultiRoomRequest b, IRequestContext r, ICommandHandler<CreateMultiRoomCommand, IReadOnlyList<Guid>> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new CreateMultiRoomCommand(
                    r.TenantId, b.GroupId, (b.Rooms ?? []).Select(l => new RoomRequestLine(l.ReservationId, l.RoomTypeId, l.Adults, l.RatePlanId)).ToList(), b.Arrival, b.Departure, b.GuestId,
                    b.GuaranteeKind, b.DepositAmount, a), ct))
                .ToHttp(ids => Results.Ok(new MultiRoomResult(ids)))))
            .RequirePermission("hotel.reservations:create").Produces<MultiRoomResult>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/package-reservations", async (PackageReservationRequest b, IRequestContext r, ICommandHandler<CreatePackageReservationCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new CreatePackageReservationCommand(r.TenantId, b.ReservationId, b.PackageId, b.Arrival, b.Departure, b.Adults, b.GuestId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/reservations/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.reservations:create").ProducesCreatedCommand();
    }

    private static void MapStayChanges(RouteGroupBuilder api)
    {
        api.MapPost("/walk-ins", async (WalkInRequest b, IRequestContext r, ICommandHandler<WalkInCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new WalkInCommand(r.TenantId, b.ReservationId, b.RoomId, b.GuestId, b.Nights, b.Adults, b.RatePlanId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/reservations/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.frontdesk:walk_in").ProducesCreatedCommand();

        api.MapPost("/reservations/{reservationId:guid}/move-room", async (Guid reservationId, MoveRoomRequest b, IRequestContext r, ICommandHandler<MoveRoomCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new MoveRoomCommand(r.TenantId, reservationId, b.ToRoomId, b.Upgrade, b.ExtraCharge, b.ExtraChargeEntryId, a), ct)).ToHttp()))
            .RequirePermission("hotel.frontdesk:move_room").ProducesNoContentCommand();

        api.MapPost("/reservations/{reservationId:guid}/departure-fee", async (Guid reservationId, DepartureFeeRequest b, IRequestContext r, ICommandHandler<PostDepartureFeeCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new PostDepartureFeeCommand(r.TenantId, reservationId, b.EntryId, b.Type, b.Amount, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/folios/{reservationId}/entries/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.frontdesk:departure_fee").ProducesCreatedCommand();
    }

    private static void MapKeys(RouteGroupBuilder api)
    {
        api.MapPost("/reservations/{reservationId:guid}/keys", async (Guid reservationId, IssueKeyRequest b, IRequestContext r, ICommandHandler<IssueKeyCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new IssueKeyCommand(r.TenantId, reservationId, b.KeyId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/keys/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.keys:issue").ProducesCreatedCommand();

        api.MapGet("/reservations/{reservationId:guid}/keys", async (Guid reservationId, IRequestContext r, IQueryHandler<ListKeysQuery, IReadOnlyList<RoomKeyView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListKeysQuery(r.TenantId, reservationId), ct)))
            .RequirePermission("hotel.keys:view").Produces<IReadOnlyList<RoomKeyView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/keys/{keyId:guid}/cancel", async (Guid keyId, ReasonRequest b, IRequestContext r, ICommandHandler<CancelKeyCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new CancelKeyCommand(r.TenantId, keyId, a), ct)).ToHttp()))
            .RequirePermission("hotel.keys:cancel").ProducesNoContentCommand();
    }

    private static void MapGroups(RouteGroupBuilder api)
    {
        api.MapPost("/group-blocks", async (DefineGroupBlockRequest b, IRequestContext r, ICommandHandler<DefineGroupBlockCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new DefineGroupBlockCommand(
                    r.TenantId, b.BlockId, b.Code, b.Name, b.Arrival, b.Departure, b.CutOffDate, b.Currency, (b.Lines ?? []).Select(l => new BlockLineInput(l.RoomTypeId, l.Rooms, l.NightlyRate)).ToList(), a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/group-blocks/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.groups:define").ProducesCreatedCommand();

        api.MapGet("/group-blocks", async (IRequestContext r, IQueryHandler<ListGroupBlocksQuery, IReadOnlyList<GroupBlockView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListGroupBlocksQuery(r.TenantId), ct)))
            .RequirePermission("hotel.groups:view").Produces<IReadOnlyList<GroupBlockView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/group-blocks/{blockId:guid}/rooms", async (Guid blockId, PickupBlockRoomRequest b, IRequestContext r, ICommandHandler<PickupBlockRoomCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new PickupBlockRoomCommand(r.TenantId, blockId, b.ReservationId, b.RoomTypeId, b.Adults, b.GuestId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/reservations/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.groups:pickup").ProducesCreatedCommand();

        api.MapPost("/group-blocks/{blockId:guid}/transfers", async (Guid blockId, TransferToMasterRequest b, IRequestContext r, ICommandHandler<TransferToGroupMasterCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new TransferToGroupMasterCommand(r.TenantId, blockId, b.ReservationId, b.EntryId, b.TransferId, b.FolioId, a), ct)).ToHttp()))
            .RequirePermission("hotel.groups:transfer").ProducesNoContentCommand();

        api.MapPost("/group-blocks/{blockId:guid}/payments", async (Guid blockId, TakeGroupPaymentRequest b, IRequestContext r, ICommandHandler<TakeGroupPaymentCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new TakeGroupPaymentCommand(r.TenantId, blockId, b.PaymentId, b.Method, b.Amount, b.IsDeposit, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/folios/{blockId}/entries/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.groups:pay").ProducesCreatedCommand();

        api.MapPost("/group-blocks/{blockId:guid}/close", async (Guid blockId, CloseGroupBlockRequest b, IRequestContext r, ICommandHandler<CloseGroupBlockCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new CloseGroupBlockCommand(r.TenantId, blockId, b.Cancel, a), ct)).ToHttp()))
            .RequirePermission("hotel.groups:close").ProducesNoContentCommand();
    }

    private static void MapPackages(RouteGroupBuilder api)
    {
        api.MapPost("/packages", async (DefinePackageRequest b, IRequestContext r, ICommandHandler<DefinePackageCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new DefinePackageCommand(
                    r.TenantId, b.PackageId, b.Code, b.Name, b.RoomTypeId, b.RoomAmountPerNight,
                    (b.Components ?? []).Select(c => new PackageComponentInput(c.Kind, c.Description, c.AmountPerNight, c.TaxRatePercent)).ToList(), a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/packages/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.packages:define").ProducesCreatedCommand();

        api.MapGet("/packages", async (IRequestContext r, IQueryHandler<ListPackagesQuery, IReadOnlyList<PackageView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListPackagesQuery(r.TenantId), ct)))
            .RequirePermission("hotel.packages:view").Produces<IReadOnlyList<PackageView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/packages/{packageId:guid}/deactivate", async (Guid packageId, ReasonRequest b, IRequestContext r, ICommandHandler<DeactivatePackageCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DeactivatePackageCommand(r.TenantId, packageId, a), ct)).ToHttp()))
            .RequirePermission("hotel.packages:deactivate").ProducesNoContentCommand();
    }

    private static void MapTasks(RouteGroupBuilder api)
    {
        api.MapPost("/housekeeping/tasks", async (AssignTaskRequest b, IRequestContext r, ICommandHandler<AssignTaskCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new AssignTaskCommand(r.TenantId, b.TaskId, b.RoomId, b.AssignedTo, b.Kind, b.Note, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/housekeeping/tasks/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.housekeeping:assign").ProducesCreatedCommand();

        api.MapPost("/housekeeping/tasks/{taskId:guid}/start", async (Guid taskId, ReasonRequest b, IRequestContext r, ICommandHandler<TaskTransitionCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new TaskTransitionCommand(r.TenantId, taskId, TaskAction.Start, a), ct)).ToHttp()))
            .RequirePermission("hotel.housekeeping:update").ProducesNoContentCommand();

        api.MapPost("/housekeeping/tasks/{taskId:guid}/complete", async (Guid taskId, ReasonRequest b, IRequestContext r, ICommandHandler<TaskTransitionCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new TaskTransitionCommand(r.TenantId, taskId, TaskAction.Complete, a), ct)).ToHttp()))
            .RequirePermission("hotel.housekeeping:update").ProducesNoContentCommand();

        api.MapPost("/housekeeping/tasks/{taskId:guid}/cancel", async (Guid taskId, ReasonRequest b, IRequestContext r, ICommandHandler<TaskTransitionCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new TaskTransitionCommand(r.TenantId, taskId, TaskAction.Cancel, a), ct)).ToHttp()))
            .RequirePermission("hotel.housekeeping:assign").ProducesNoContentCommand();

        api.MapGet("/housekeeping/tasks", async (
            string? status, Guid? assignedTo, Guid? roomId, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext r, IQueryHandler<ListTasksQuery, HousekeepingTaskPage> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListTasksQuery(r.TenantId, status, assignedTo, roomId, beforeAt, beforeId, take ?? 50), ct)))
            .RequirePermission("hotel.housekeeping:view").Produces<HousekeepingTaskPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/housekeeping/room-status", async (Guid? roomTypeId, IRequestContext r, IQueryHandler<RoomStatusQuery, RoomStatusReport> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new RoomStatusQuery(r.TenantId, roomTypeId), ct)))
            .RequirePermission("hotel.housekeeping:view").Produces<RoomStatusReport>(StatusCodes.Status200OK).ProducesQueryProblems();
    }
}
