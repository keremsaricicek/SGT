using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Billing;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.FrontOffice;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Application.Pricing;
using Sgt.Modules.Hotel.Application.Reservations;

namespace Sgt.DemoData.Steps;

/// <summary>
/// S Vista vitrini: fiyat planı + sezon, plana bağlı kapanmış konaklama ve kesilmiş fatura, grup bloğu (bir oda alınmış),
/// kat hizmeti görevleri. Odalar hiç temizlenmemiş olan 9. ve 10. odalardır; kat görevleri 7. ve 8. odadadır.
/// </summary>
public sealed class HotelShowcaseSeeder(DemoCommands commands, HotelDesk hotel, DemoOutbox outbox) : IDemoStep
{
    public int Order => 86;

    public string Name => "S Vista fiyat planı, grup bloğu, fatura, kat görevleri";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var desk = run.Audit(DemoUsers.Cashier.Id);
        var manager = run.Audit(DemoUsers.CasinoManager.Id);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(run.Clock.UtcNow, BusinessCalendar.TimeZone).DateTime);
        var deluxe = run.RoomTypes[1];

        // Fiyat planı ve sezon.
        var planId = run.NextGuid();
        await commands.Ask<ICommandHandler<DefineRatePlanCommand, Guid>, Guid>(
            "fiyat planı", h => h.Handle(new DefineRatePlanCommand(run.Tenant, planId, deluxe, "ERKEN", "Erken rezervasyon (demo)", 4_200m, 1, manager), ct));
        await commands.Ask<ICommandHandler<AddRateSeasonCommand, Guid>, Guid>(
            "sezon", h => h.Handle(new AddRateSeasonCommand(run.Tenant, planId, run.NextGuid(), today, today.AddDays(60), 4_500m, 1, false, false, manager), ct));

        // Plana bağlı, ödenmiş ve kapanmış konaklama; fatura.
        var stay = await ClosedStay(run, run.Rooms[9], deluxe, planId, "DEMO-INV-001", ct);
        await commands.Ask<ICommandHandler<IssueInvoiceCommand, IssuedInvoice>, IssuedInvoice>(
            "fatura", h => h.Handle(new IssueInvoiceCommand(run.Tenant, run.NextGuid(), stay, "Demo Turizm Ltd.", "1234567890", desk), ct));

        // Faturası henüz kesilmemiş ikinci kapanmış konaklama (suit): demo betiği faturayı ekrandan keser.
        await ClosedStay(run, run.Rooms[10], run.RoomTypes[2], null, "DEMO-INV-002", ct);

        // Grup bloğu: kesinti tarihi yakın, bir oda alınmış.
        var blockId = run.NextGuid();
        var arrival = today.AddDays(14);
        await commands.Ask<ICommandHandler<DefineGroupBlockCommand, Guid>, Guid>(
            "grup bloğu",
            h => h.Handle(new DefineGroupBlockCommand(
                run.Tenant, blockId, "GRP-DEMO", "Demo Kongresi", arrival, arrival.AddDays(3), today.AddDays(7), "TRY",
                [new BlockLineInput(run.RoomTypes[0], 3, 3_000m), new BlockLineInput(deluxe, 2, 4_400m)], manager), ct));
        await commands.Ask<ICommandHandler<PickupBlockRoomCommand, Guid>, Guid>(
            "blok odası", h => h.Handle(new PickupBlockRoomCommand(run.Tenant, blockId, run.NextGuid(), run.RoomTypes[0], 2, null, desk), ct));

        // Kat hizmeti görevleri: biri sürüyor, biri atanmış.
        var taskId = run.NextGuid();
        await commands.Ask<ICommandHandler<AssignTaskCommand, Guid>, Guid>(
            "kat görevi", h => h.Handle(new AssignTaskCommand(run.Tenant, taskId, run.Rooms[7], DemoUsers.Cashier.Id.Value, "Cleaning", "Çıkış sonrası temizlik (demo)", manager), ct));
        await commands.Do<ICommandHandler<TaskTransitionCommand>>("görev başlatma", h => h.Handle(new TaskTransitionCommand(run.Tenant, taskId, TaskAction.Start, desk), ct));
        await commands.Ask<ICommandHandler<AssignTaskCommand, Guid>, Guid>(
            "kat görevi 2", h => h.Handle(new AssignTaskCommand(run.Tenant, run.NextGuid(), run.Rooms[8], DemoUsers.Cashier.Id.Value, "Turndown", "Akşam hazırlığı (demo)", manager), ct));
        await outbox.DrainAll(ct);
    }

    /// <summary>Misafir kaydı, giriş, gece ücreti, tahsilat ve çıkış: kapanmış folio. Konaklama bugünden yarına, tek gecedir.</summary>
    private async Task<Guid> ClosedStay(DemoRun run, Guid room, Guid roomType, Guid? ratePlan, string document, CancellationToken ct)
    {
        var desk = run.Audit(DemoUsers.Cashier.Id);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(run.Clock.UtcNow, BusinessCalendar.TimeZone).DateTime);
        var guestId = run.NextGuid();
        await commands.Ask<ICommandHandler<RegisterGuestCommand, Guid>, Guid>(
            "konaklama misafiri", h => h.Handle(new RegisterGuestCommand(run.Tenant, guestId, "Demo", "Misafir", "TR", new DateOnly(1985, 5, 5), "Passport", document, null, desk), ct));
        await hotel.Ready(run, room, ct);
        var stay = run.NextGuid();
        await commands.Ask<ICommandHandler<CreateReservationCommand, Guid>, Guid>(
            "kapanan konaklama", h => h.Handle(new CreateReservationCommand(run.Tenant, stay, roomType, today, today.AddDays(1), 2, guestId, desk, ratePlan), ct));
        await commands.Do<ICommandHandler<CheckInCommand>>("giriş", h => h.Handle(new CheckInCommand(run.Tenant, stay, room, desk), ct));
        await commands.Ask<ICommandHandler<PostNightsCommand, int>, int>("gece ücreti", h => h.Handle(new PostNightsCommand(run.Tenant, stay, desk), ct));
        var folio = await commands.Query<GetFolioQuery, FolioView?>(new GetFolioQuery(run.Tenant, stay), ct) ?? throw new DemoSeedException("Folio okunamadı.");
        await commands.Ask<ICommandHandler<TakePaymentCommand, PaymentResult>, PaymentResult>(
            "folio tahsilatı", h => h.Handle(new TakePaymentCommand(run.Tenant, stay, run.NextGuid(), "Card", folio.Balance, null, false, desk), ct));
        await commands.Do<ICommandHandler<CheckOutCommand>>("çıkış", h => h.Handle(new CheckOutCommand(run.Tenant, stay, desk), ct));
        return stay;
    }
}
