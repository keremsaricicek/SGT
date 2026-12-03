using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Terminals;

public sealed record RegisterTerminalCommand(TenantId TenantId, string Code, TerminalKind Kind, AuditContext Audit);

/// <summary>Casino cihazı kaydı (Spec 027 KK1).</summary>
public sealed class RegisterTerminalHandler(ITerminalRepository terminals, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RegisterTerminalCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RegisterTerminalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var terminal = CasinoTerminal.Register(Guid.NewGuid(), command.TenantId, command.Code, command.Kind, command.Audit, clock.UtcNow);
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
        return terminal.Value.Id;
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

/// <summary>Kişisel cihaz kuralı (kararlar 9b): işlem yalnız kayıtlı ve etkin casino cihazından yapılır (Spec 027 KK2).</summary>
internal static class DeviceRule
{
    public static async Task<Result> Ensure(ITerminalRepository terminals, TenantId tenantId, AuditContext audit, CancellationToken ct) =>
        await terminals.IsActive(tenantId, audit.Terminal, ct) ? Result.Success() : FloorErrors.DeviceNotRegistered;
}
