using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Periods;

/// <summary>RequestId istemcinin idempotency anahtarıdır. Kapatma geri alınmaz; yalnız dört gözlü yeniden açma (Spec 052) ve ardından yeniden kapatma vardır.</summary>
public sealed record ClosePeriodCommand(TenantId TenantId, Guid RequestId, int Year, int Month, AuditContext Audit);

public sealed record ListPeriodsQuery(TenantId TenantId, string? Cursor, int Limit);

public sealed class ClosePeriodHandler(IPeriodRepository periods, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock) : ICommandHandler<ClosePeriodCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ClosePeriodCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!PeriodLock.IsValid(command.Year, command.Month))
        {
            return AccountingErrors.InvalidPeriod;
        }

        var existing = await periods.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.Year == command.Year && existing.Month == command.Month ? existing.Id : AccountingErrors.DuplicateRequestMismatch;
        }

        var existingReclosure = await periods.GetReclosure(command.TenantId, command.RequestId, ct);
        if (existingReclosure is not null)
        {
            return existingReclosure.IsSameRequest(command.Year, command.Month) ? existingReclosure.Id : AccountingErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        if (await periods.Exists(command.TenantId, command.Year, command.Month, ct))
        {
            // Kilit var: yalnız onaylı yeniden açılmış (etkin açık) dönem tekrar kapatılabilir.
            if (await periods.OpenReopeningId(command.TenantId, command.Year, command.Month, ct) is not { } reopeningId)
            {
                return AccountingErrors.PeriodAlreadyClosed;
            }

            var generation = await periods.LastGeneration(command.TenantId, command.Year, command.Month, ct) + 1;
            periods.AddReclosure(new PeriodReclosure(command.RequestId, command.TenantId, command.Year, command.Month, reopeningId, generation, command.Audit, at));
            outbox.Add(Changes.Of(command.TenantId, command.Audit, at, command.RequestId, "PeriodReclosed", $"{command.Year}-{command.Month:00} nesil {generation}"));
            await unitOfWork.Commit(ct);
            return command.RequestId;
        }

        var periodLock = new PeriodLock(command.RequestId, command.TenantId, command.Year, command.Month, command.Audit, at);
        periods.Add(periodLock);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, at, periodLock.Id, "PeriodClosed", $"{command.Year}-{command.Month:00}"));
        await unitOfWork.Commit(ct);
        return periodLock.Id;
    }
}

public sealed class ListPeriodsHandler(IPeriodRepository periods) : IQueryHandler<ListPeriodsQuery, Result<PeriodPage>>
{
    public async Task<Result<PeriodPage>> Handle(ListPeriodsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        int? before = null;
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            if (!int.TryParse(query.Cursor, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var key))
            {
                return AccountingErrors.InvalidPage;
            }

            before = key;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await periods.List(query.TenantId, before, limit + 1, ct);
        var items = rows.Take(limit).ToList();
        var views = items.Select(p => new PeriodView(p.Id, p.Year, p.Month, p.LockedAt, p.Audit.Actor.Value)).ToList();
        return new PeriodPage(views, rows.Count > limit ? $"{(items[^1].Year * 100) + items[^1].Month}" : null);
    }
}
