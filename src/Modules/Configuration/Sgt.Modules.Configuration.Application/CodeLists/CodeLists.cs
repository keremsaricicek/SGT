using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Application.Ports;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Configuration.Domain;

namespace Sgt.Modules.Configuration.Application.CodeLists;

public sealed record DefineCodeEntryCommand(TenantId TenantId, string List, string Code, string NameTr, string NameEn, int SortOrder, AuditContext Audit);

/// <summary>
/// Yeni kod tanımlar. İdempotent: aynı (liste, kod) aynı ad/sırayla tekrar gelirse etkisiz başarı; farklıysa 409 (düzenleme ucu kullanılır).
/// Eşzamanlı ikinci tanım benzersizlik ihlaliyle 409 olur. Denetim olayı aynı transaction'da outbox'a yazılır.
/// </summary>
public sealed class DefineCodeEntryHandler(ICodeListStore store, IConfigurationOutbox outbox, IConfigurationUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DefineCodeEntryCommand>
{
    public async Task<Result> Handle(DefineCodeEntryCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = clock.UtcNow;
        var entry = CodeListEntry.Define(command.TenantId, command.List, command.Code, command.NameTr, command.NameEn, command.SortOrder, command.Audit, now);
        if (entry.IsFailure)
        {
            return entry;
        }

        var e = entry.Value;
        if (await store.Get(e.TenantId, e.List, e.Code, ct) is { } existing)
        {
            return existing.SameDefinition(command.NameTr, command.NameEn, command.SortOrder) ? Result.Success() : ConfigurationErrors.CodeEntryExists;
        }

        store.Add(e);
        outbox.Add(new CodeListEntryChangedV1(Guid.NewGuid(), command.Audit.CorrelationId, now, e.TenantId, command.Audit, e.List, e.Code, "Defined", true));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return ConfigurationErrors.CodeEntryExists;
        }

        return Result.Success();
    }
}

public sealed record EditCodeEntryCommand(TenantId TenantId, string List, string Code, string NameTr, string NameEn, int SortOrder, AuditContext Audit);

/// <summary>Ad (TR/EN) ve sırayı düzenler; kod değişmez. Değişiklik yoksa etkisiz başarı (denetim olayı yazılmaz).</summary>
public sealed class EditCodeEntryHandler(ICodeListStore store, IConfigurationOutbox outbox, IConfigurationUnitOfWork unitOfWork, IClock clock) : ICommandHandler<EditCodeEntryCommand>
{
    public async Task<Result> Handle(EditCodeEntryCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var list = CodeListKinds.Normalize(command.List);
        var code = CodeListEntry.NormalizeCode(command.Code);
        if (list is null || code is null)
        {
            return ConfigurationErrors.CodeEntryNotFound;
        }

        var entry = await store.Get(command.TenantId, list, code, ct);
        if (entry is null)
        {
            return ConfigurationErrors.CodeEntryNotFound;
        }

        var now = clock.UtcNow;
        var changed = entry.Edit(command.NameTr, command.NameEn, command.SortOrder, command.Audit, now);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (!changed.Value)
        {
            return Result.Success();
        }

        store.Update(entry);
        outbox.Add(new CodeListEntryChangedV1(Guid.NewGuid(), command.Audit.CorrelationId, now, entry.TenantId, command.Audit, entry.List, entry.Code, "Edited", entry.IsActive));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record SetCodeEntryActiveCommand(TenantId TenantId, string List, string Code, bool Active, AuditContext Audit);

/// <summary>Pasife alır / yeniden açar (silme yok). Zaten o durumdaysa etkisiz başarı.</summary>
public sealed class SetCodeEntryActiveHandler(ICodeListStore store, IConfigurationOutbox outbox, IConfigurationUnitOfWork unitOfWork, IClock clock) : ICommandHandler<SetCodeEntryActiveCommand>
{
    public async Task<Result> Handle(SetCodeEntryActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var list = CodeListKinds.Normalize(command.List);
        var code = CodeListEntry.NormalizeCode(command.Code);
        var entry = list is null || code is null ? null : await store.Get(command.TenantId, list, code, ct);
        if (entry is null)
        {
            return ConfigurationErrors.CodeEntryNotFound;
        }

        var now = clock.UtcNow;
        if (!entry.SetActive(command.Active, command.Audit, now))
        {
            return Result.Success();
        }

        store.Update(entry);
        outbox.Add(new CodeListEntryChangedV1(
            Guid.NewGuid(), command.Audit.CorrelationId, now, entry.TenantId, command.Audit, entry.List, entry.Code, command.Active ? "Activated" : "Deactivated", entry.IsActive));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListCodeEntriesQuery(TenantId TenantId, string List, bool IncludeInactive);

/// <summary>Bir listenin kayıtları (sıra, kod). Bilinmeyen liste → <see cref="ConfigurationErrors.UnknownCodeList"/>.</summary>
public sealed class ListCodeEntriesHandler(ICodeListStore store) : IQueryHandler<ListCodeEntriesQuery, Result<IReadOnlyList<CodeListEntryDto>>>
{
    public async Task<Result<IReadOnlyList<CodeListEntryDto>>> Handle(ListCodeEntriesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var list = CodeListKinds.Normalize(query.List);
        if (list is null)
        {
            return ConfigurationErrors.UnknownCodeList;
        }

        IReadOnlyList<CodeListEntryDto> items = (await store.List(query.TenantId, list, query.IncludeInactive, ct)).Select(ToDto).ToList();
        return Result.Success(items);
    }

    internal static CodeListEntryDto ToDto(CodeListEntry e) => new(e.List, e.Code, e.NameTr, e.NameEn, e.SortOrder, e.IsActive);
}

/// <summary>Diğer modüllerin okuduğu arayüz (Contracts).</summary>
public sealed class CodeListQuery(ICodeListStore store) : ICodeListQuery
{
    public async Task<IReadOnlyList<CodeListEntryDto>> Active(TenantId tenantId, string list, CancellationToken ct)
    {
        var l = CodeListKinds.Normalize(list);
        return l is null ? [] : (await store.List(tenantId, l, false, ct)).Select(ListCodeEntriesHandler.ToDto).ToList();
    }

    public async Task<bool> IsActive(TenantId tenantId, string list, string code, CancellationToken ct)
    {
        var l = CodeListKinds.Normalize(list);
        var c = CodeListEntry.NormalizeCode(code);
        return l is not null && c is not null && await store.Get(tenantId, l, c, ct) is { IsActive: true };
    }
}
