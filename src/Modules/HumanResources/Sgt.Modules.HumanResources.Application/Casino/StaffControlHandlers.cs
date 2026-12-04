using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Casino;

/// <summary>Personeli oyuncu kaydıyla eşler (PlayerId boşsa eşleşmeyi çözer). Oyun yasağı bu eşleşmeyle oyuncu tarafında işler.</summary>
public sealed record LinkPlayerCommand(TenantId TenantId, EmployeeId EmployeeId, Guid? PlayerId, AuditContext Audit);

public sealed class LinkPlayerHandler(IEmployeeRepository employees, IPlayerDirectory players, IGamingBanRepository bans, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock) : ICommandHandler<LinkPlayerCommand>
{
    public async Task<Result> Handle(LinkPlayerCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        // Etkin oyun yasağı varken MEVCUT bağ değiştirilemez/çözülemez (yasak, dört gözlü kaldırma akışı olmadan atlatılamaz).
        var ban = await bans.ActiveFor(command.TenantId, employee.Id, ct);
        if (ban is not null && employee.LinkedPlayerId is not null && employee.LinkedPlayerId != command.PlayerId)
        {
            return HrErrors.GamingBanActive;
        }

        if (command.PlayerId is { } player)
        {
            if (employee.LinkedPlayerId == player)
            {
                return Result.Success();
            }

            if (!await players.Exists(command.TenantId, player, ct))
            {
                return HrErrors.PlayerNotFound;
            }

            if (await employees.PlayerLinkedElsewhere(command.TenantId, player, employee.Id, ct))
            {
                return HrErrors.PlayerAlreadyLinked;
            }
        }
        else if (employee.LinkedPlayerId is null)
        {
            return Result.Success();
        }

        var previous = employee.LinkedPlayerId;
        var at = clock.UtcNow;
        employee.LinkPlayer(command.PlayerId);
        employees.Save(employee);
        outbox.Add(Staff.Changed(employee, command.Audit, at, employee.Id.Value, command.PlayerId is null ? "PlayerUnlinked" : "PlayerLinked"));
        if (ban is not null)
        {
            // Yasak yeni bağlanan oyuncu için yürürlüğe girer; bağ değişirse eski/yeni PlayerId için olay yayımlanır.
            if (previous is not null && previous != command.PlayerId)
            {
                outbox.Add(new StaffGamingBanChangedV1(Guid.NewGuid(), command.Audit.CorrelationId, at, command.TenantId, command.Audit, ban.Id, employee.Number.Value, previous, false));
            }

            if (command.PlayerId is not null)
            {
                outbox.Add(new StaffGamingBanChangedV1(Guid.NewGuid(), command.Audit.CorrelationId, at, command.TenantId, command.Audit, ban.Id, employee.Number.Value, command.PlayerId, true));
            }
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GamingBanView(Guid Id, Guid EmployeeId, string Reason, bool IsActive, Guid AddedBy, DateTimeOffset AddedAt, Guid? RemovedBy, DateTimeOffset? RemovedAt)
{
    public static GamingBanView From(GamingBan b) =>
        new(b.Id, b.EmployeeId.Value, b.Reason, b.IsActive, b.AddedAudit.Actor.Value, b.AddedAt, b.RemovedAudit?.Actor.Value, b.RemovedAt);
}

/// <summary>RequestId yasak kimliğidir (idempotency). Gerekçe kısa olmalı; kişisel/sağlık verisi yazılmaz.</summary>
public sealed record AddGamingBanCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, string Reason, AuditContext Audit);

public sealed class AddGamingBanHandler(IEmployeeRepository employees, IGamingBanRepository bans, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<AddGamingBanCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AddGamingBanCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await bans.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(employee.Id, command.Reason) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        var ban = GamingBan.Add(command.RequestId, employee, command.Reason, command.Audit, at);
        if (ban.IsFailure)
        {
            return ban.Error;
        }

        if (await bans.ActiveExists(command.TenantId, employee.Id, ct))
        {
            return HrErrors.GamingBanExists;
        }

        bans.Add(ban.Value);
        outbox.Add(new StaffGamingBanChangedV1(Guid.NewGuid(), command.Audit.CorrelationId, at, command.TenantId, command.Audit, ban.Value.Id, employee.Number.Value, employee.LinkedPlayerId, true));
        await unitOfWork.Commit(ct);
        return ban.Value.Id;
    }
}

public sealed record RemoveGamingBanCommand(TenantId TenantId, Guid BanId, AuditContext Audit);

/// <summary>Dört göz: yasağı ekleyen kişi kaldıramaz.</summary>
public sealed class RemoveGamingBanHandler(IEmployeeRepository employees, IGamingBanRepository bans, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RemoveGamingBanCommand>
{
    public async Task<Result> Handle(RemoveGamingBanCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var ban = await bans.Get(command.TenantId, command.BanId, ct);
        var employee = ban is null ? null : await employees.Get(command.TenantId, ban.EmployeeId, ct);
        if (ban is null || employee is null)
        {
            return HrErrors.GamingBanNotFound;
        }

        var at = clock.UtcNow;
        var removed = ban.Remove(command.Audit, at);
        if (removed.IsFailure)
        {
            return removed;
        }

        bans.SaveRemoval(ban);
        outbox.Add(new StaffGamingBanChangedV1(Guid.NewGuid(), command.Audit.CorrelationId, at, command.TenantId, command.Audit, ban.Id, employee.Number.Value, employee.LinkedPlayerId, false));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListGamingBansQuery(TenantId TenantId, EmployeeId? EmployeeId, bool? Active, string? Cursor, int Limit);

public sealed class ListGamingBansHandler(IGamingBanRepository bans) : IQueryHandler<ListGamingBansQuery, Result<Page<GamingBanView>>>
{
    public async Task<Result<Page<GamingBanView>>> Handle(ListGamingBansQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await bans.List(query.TenantId, new RecordPageRequest(query.EmployeeId, null, query.Active, null, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, GamingBanView.From, r => (r.AddedAt, r.Id));
    }
}

public sealed record BlacklistView(
    Guid Id, string DocumentType, string MaskedDocumentNumber, string FirstName, string LastName, string Reason, bool IsActive, Guid AddedBy, DateTimeOffset AddedAt, Guid? RemovedBy)
{
    public static BlacklistView From(StaffBlacklistEntry e) =>
        new(e.Id, e.DocumentType.ToString(), e.MaskedDocumentNumber, e.FirstName, e.LastName, e.Reason, e.IsActive, e.AddedAudit.Actor.Value, e.AddedAt, e.RemovedAudit?.Actor.Value);
}

/// <summary>RequestId kayıt kimliğidir (idempotency). Kimlik numarası şifreli saklanır, yalnız maskeli döner.</summary>
public sealed record AddBlacklistCommand(TenantId TenantId, Guid RequestId, IdentityDocumentType DocumentType, string DocumentNumber, string FirstName, string LastName, string Reason, AuditContext Audit);

public sealed class AddBlacklistHandler(IBlacklistRepository blacklist, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock) : ICommandHandler<AddBlacklistCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AddBlacklistCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var at = clock.UtcNow;
        var entry = StaffBlacklistEntry.Add(command.RequestId, command.TenantId, command.DocumentType, command.DocumentNumber, command.FirstName, command.LastName, command.Reason, command.Audit, at);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        var existing = await blacklist.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(command.DocumentType, command.DocumentNumber, command.FirstName, command.LastName, command.Reason) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        if (await blacklist.ActiveExists(command.TenantId, entry.Value.DocumentType, entry.Value.DocumentNumber, ct))
        {
            return HrErrors.BlacklistExists;
        }

        blacklist.Add(entry.Value);
        outbox.Add(StaffAudit.For(command.TenantId, command.Audit, at, entry.Value.Id, "KARALISTE", "BlacklistAdded"));
        await unitOfWork.Commit(ct);
        return entry.Value.Id;
    }
}

public sealed record RemoveBlacklistCommand(TenantId TenantId, Guid EntryId, AuditContext Audit);

public sealed class RemoveBlacklistHandler(IBlacklistRepository blacklist, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock) : ICommandHandler<RemoveBlacklistCommand>
{
    public async Task<Result> Handle(RemoveBlacklistCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entry = await blacklist.Get(command.TenantId, command.EntryId, ct);
        if (entry is null)
        {
            return HrErrors.BlacklistNotFound;
        }

        var at = clock.UtcNow;
        var removed = entry.Remove(command.Audit, at);
        if (removed.IsFailure)
        {
            return removed;
        }

        blacklist.SaveRemoval(entry);
        outbox.Add(StaffAudit.For(command.TenantId, command.Audit, at, entry.Id, "KARALISTE", "BlacklistRemoved"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListBlacklistQuery(TenantId TenantId, bool? Active, string? Cursor, int Limit);

public sealed class ListBlacklistHandler(IBlacklistRepository blacklist) : IQueryHandler<ListBlacklistQuery, Result<Page<BlacklistView>>>
{
    public async Task<Result<Page<BlacklistView>>> Handle(ListBlacklistQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await blacklist.List(query.TenantId, new RecordPageRequest(null, null, query.Active, null, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, BlacklistView.From, r => (r.AddedAt, r.Id));
    }
}
