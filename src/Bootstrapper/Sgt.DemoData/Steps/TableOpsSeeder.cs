using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.TableOps;
using Sgt.Modules.Finance.Application.Treasury;
using Sgt.Modules.Finance.Domain;

namespace Sgt.DemoData.Steps;

/// <summary>
/// Ana kasa stoğu, masa fill'i (onaylı ve bekleyen) ve drop sayımı (Spec 055–058). Pit boss ister, casino müdürü onaylar (dört göz).
/// Masa, <see cref="LiveFloor"/>'un açtığı ilk masadır. İstek kimlikleri tohumdan gelir; adım bir tenant'ta bir kez çalışır.
/// </summary>
public sealed class TableOpsSeeder(DemoCommands commands, DemoOutbox outbox) : IDemoStep
{
    private static readonly VaultOperationKind[] ExternalKinds = [VaultOperationKind.ExternalIn, VaultOperationKind.ExternalOut];
    private static readonly VaultOperationKind[] MovementKinds = [VaultOperationKind.TableFill, VaultOperationKind.TableCredit];
    private static readonly VaultOperationKind[] DropKinds = [VaultOperationKind.TableDrop, VaultOperationKind.TableDropCorrection];

    public int Order => 82;

    public string Name => "Masa fill ve drop";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var table = run.Tables[0];
        var maker = run.Audit(DemoUsers.PitBoss.Id);

        // Ana kasaya chip ve nakit girer (kasiyer ister, müdür onaylar).
        var stockId = run.NextGuid();
        DrawerAmount[] stock = [new(Instrument.Chips, table.Currency, 250_000m), new(Instrument.Cash, table.Currency, 300_000m)];
        await commands.Ask<ICommandHandler<RequestVaultOperationCommand, Guid>, Guid>(
            "kasa stoğu", h => h.Handle(new RequestVaultOperationCommand(run.Tenant, stockId, VaultOperationKind.ExternalIn, null, stock, "Gün başı stok (demo)", run.Audit(DemoUsers.Cashier.Id)), ct));
        await commands.Do<ICommandHandler<DecideVaultOperationCommand>>(
            "kasa stoğu onayı", h => h.Handle(new DecideVaultOperationCommand(run.Tenant, stockId, true, ExternalKinds, run.Audit(DemoUsers.CasinoManager.Id)), ct));

        // Onaylı fill + bekleyen fill (onay kutusunda görünür).
        var fillId = run.NextGuid();
        DrawerAmount[] fill = [new(Instrument.Chips, table.Currency, 25_000m)];
        await commands.Ask<ICommandHandler<RequestTableMovementCommand, Guid>, Guid>(
            "masa fill", h => h.Handle(new RequestTableMovementCommand(run.Tenant, fillId, VaultOperationKind.TableFill, table.Code, fill, "Akşam doldurma (demo)", maker), ct));
        await commands.Do<ICommandHandler<DecideTableOperationCommand>>(
            "masa fill onayı", h => h.Handle(new DecideTableOperationCommand(run.Tenant, fillId, true, MovementKinds, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        DrawerAmount[] pending = [new(Instrument.Chips, table.Currency, 10_000m)];
        await commands.Ask<ICommandHandler<RequestTableMovementCommand, Guid>, Guid>(
            "bekleyen fill", h => h.Handle(new RequestTableMovementCommand(run.Tenant, run.NextGuid(), VaultOperationKind.TableFill, table.Code, pending, "Onay bekleyen fill (demo)", maker), ct));

        // Drop sayımı: sayılan beklenenden fazla (fark işareti görünür).
        var sessionId = run.NextGuid();
        await commands.Ask<ICommandHandler<OpenDropSessionCommand, Guid>, Guid>("drop oturumu", h => h.Handle(new OpenDropSessionCommand(run.Tenant, sessionId, maker), ct));
        var dropId = run.NextGuid();
        DrawerAmount[] counted = [new(Instrument.Cash, table.Currency, 48_000m)];
        DrawerAmount[] expected = [new(Instrument.Cash, table.Currency, 45_000m)];
        await commands.Ask<ICommandHandler<RequestDropCountCommand, Guid>, Guid>(
            "drop sayımı", h => h.Handle(new RequestDropCountCommand(run.Tenant, dropId, sessionId, table.Code, counted, expected, "Gün sonu sayımı (demo)", maker), ct));
        await commands.Do<ICommandHandler<DecideTableOperationCommand>>(
            "drop onayı", h => h.Handle(new DecideTableOperationCommand(run.Tenant, dropId, true, DropKinds, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        await commands.Do<ICommandHandler<CloseDropSessionCommand>>("drop oturumu kapanışı", h => h.Handle(new CloseDropSessionCommand(run.Tenant, sessionId, maker), ct));
        await outbox.DrainAll(ct);
    }
}
