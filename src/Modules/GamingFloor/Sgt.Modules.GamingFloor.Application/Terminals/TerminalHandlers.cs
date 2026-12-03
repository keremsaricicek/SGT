using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Terminals;

public sealed record RegisterTerminalCommand(TenantId TenantId, string Code, TerminalKind Kind, AuditContext Audit);

/// <summary>DeviceKey yalnız bu yanıtta, bir kez döner; sunucuda yalnız özeti vardır. Cihaz bunu X-Terminal-Key başlığıyla gönderir.</summary>
public sealed record TerminalRegistration(Guid TerminalId, string DeviceKey);

/// <summary>Casino cihazı kaydı (Spec 027 KK1).</summary>
public sealed class RegisterTerminalHandler(ITerminalRepository terminals, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RegisterTerminalCommand, TerminalRegistration>
{
    public async Task<Result<TerminalRegistration>> Handle(RegisterTerminalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var key = DeviceKey.Generate();
        var terminal = CasinoTerminal.Register(Guid.NewGuid(), command.TenantId, command.Code, command.Kind, DeviceKey.Hash(key), command.Audit, clock.UtcNow);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        if (await terminals.GetByCode(command.TenantId, terminal.Value.Code, ct) is not null)
        {
            return FloorErrors.TerminalAlreadyRegistered;
        }

        terminals.Add(terminal.Value);
        await unitOfWork.Commit(ct);
        return new TerminalRegistration(terminal.Value.Id, key);
    }
}

public sealed record RevokeTerminalCommand(TenantId TenantId, Guid TerminalId, AuditContext Audit);

public sealed class RevokeTerminalHandler(ITerminalRepository terminals, IFloorUnitOfWork unitOfWork, IClock clock) : ICommandHandler<RevokeTerminalCommand>
{
    public async Task<Result> Handle(RevokeTerminalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var terminal = await terminals.Get(command.TenantId, command.TerminalId, ct);
        if (terminal is null)
        {
            return FloorErrors.TerminalNotFound;
        }

        var result = terminal.Revoke(command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record RotateTerminalKeyCommand(TenantId TenantId, Guid TerminalId, AuditContext Audit);

/// <summary>Cihaz sırrını yeniler (yetki live.devices:rotate); yeni sır yalnız bu yanıtta döner.</summary>
public sealed class RotateTerminalKeyHandler(ITerminalRepository terminals, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RotateTerminalKeyCommand, TerminalRegistration>
{
    public async Task<Result<TerminalRegistration>> Handle(RotateTerminalKeyCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var terminal = await terminals.Get(command.TenantId, command.TerminalId, ct);
        if (terminal is null)
        {
            return FloorErrors.TerminalNotFound;
        }

        var key = DeviceKey.Generate();
        var result = terminal.RotateKey(DeviceKey.Hash(key), command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.Commit(ct);
        return new TerminalRegistration(terminal.Id, key);
    }
}

public sealed record ListTerminalsQuery(TenantId TenantId);

public sealed record TerminalView(Guid TerminalId, string Code, string Kind, bool IsActive, DateTimeOffset RegisteredAt, DateTimeOffset? RevokedAt);

public sealed class ListTerminalsHandler(ITerminalRepository terminals) : IQueryHandler<ListTerminalsQuery, IReadOnlyList<TerminalView>>
{
    public async Task<IReadOnlyList<TerminalView>> Handle(ListTerminalsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await terminals.List(query.TenantId, ct))
            .OrderBy(t => t.Code, StringComparer.Ordinal)
            .Select(t => new TerminalView(t.Id, t.Code, t.Kind.ToString(), t.IsActive, t.RegisteredAt, t.RevokedAt))
            .ToList();
    }
}
