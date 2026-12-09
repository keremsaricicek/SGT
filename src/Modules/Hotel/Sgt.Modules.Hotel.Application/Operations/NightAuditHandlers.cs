using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.FrontOffice;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Operations;

public sealed record RunNightAuditCommand(TenantId TenantId, DateOnly BusinessDate, AuditContext Audit);

public sealed record NightAuditView(DateOnly BusinessDate, int StaysProcessed, int NightsPosted, int NoShows, bool AlreadyClosed, DateTimeOffset ClosedAt);

/// <summary>
/// Otomatik gece denetimi (Spec 060): iş gününü kapatır. (1) Giriş yapmış her konaklamaya eksik oda ücreti geceleri iş gününe kadar yazılır
/// (anahtar folio + gece: tekrar çift kayıt üretmez); (2) girişi yapılmamış Onaylı rezervasyonlar (giriş günü ≤ iş günü) No-show olur; (3) kapanış kaydı yazılır.
/// İş günleri sırayla kapanır; kapanmış gün için tekrar çalıştırma kaydı aynen döner, hiçbir şey yazmaz. Partiler halinde commit edilir; yarıda kesilirse tekrar çalıştırma kalanı tamamlar.
/// </summary>
public sealed class RunNightAuditHandler(
    IReservationRepository reservations, FolioAccess access, INightAuditRepository audits, IClock clock, IHotelUnitOfWork unitOfWork, PackageNightSupplier? packages = null)
    : ICommandHandler<RunNightAuditCommand, NightAuditView>
{
    public const int BatchSize = 100;

    public async Task<Result<NightAuditView>> Handle(RunNightAuditCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.BusinessDate > clock.LocalToday())
        {
            return HotelErrors.AuditDateInFuture;
        }

        var stays = 0;
        var nights = 0;
        var noShows = 0;
        Guid? after = null;
        while (true)
        {
            await audits.Lock(command.TenantId, ct);
            if (await audits.Get(command.TenantId, command.BusinessDate, ct) is { } closed)
            {
                return View(closed, true);
            }

            if (await audits.LastClosed(command.TenantId, ct) is { } last && command.BusinessDate != last.AddDays(1))
            {
                return HotelErrors.AuditOutOfSequence;
            }

            var batch = await reservations.InHouseForAudit(command.TenantId, command.BusinessDate, after, BatchSize, ct);
            if (batch.Count == 0)
            {
                break;
            }

            var now = clock.UtcNow;
            var components = packages is null ? null : await packages.Many(command.TenantId, batch.Select(b => b.Id).ToList(), ct);
            foreach (var stay in batch)
            {
                var folio = await access.GetOrOpen(command.TenantId, stay, command.Audit, ct);
                var posted = NightPoster.Post(folio, stay, command.BusinessDate, command.Audit, now, components?.GetValueOrDefault(stay.Id));
                if (posted.IsFailure)
                {
                    return posted.Error;
                }

                nights += posted.Value;
                stays++;
            }

            after = batch[^1].Id;
            await unitOfWork.Commit(ct);
        }

        while (true)
        {
            await audits.Lock(command.TenantId, ct);
            if (await audits.Get(command.TenantId, command.BusinessDate, ct) is { } closed)
            {
                return View(closed, true);
            }

            var missed = await reservations.MissedArrivals(command.TenantId, command.BusinessDate, BatchSize, ct);
            if (missed.Count == 0)
            {
                break;
            }

            var now = clock.UtcNow;
            foreach (var reservation in missed)
            {
                var result = reservation.MarkNoShowAtAudit(command.BusinessDate, command.Audit, now);
                if (result.IsFailure)
                {
                    return result.Error;
                }

                noShows++;
            }

            await unitOfWork.Commit(ct);
        }

        var run = new NightAuditRun(Guid.NewGuid(), command.TenantId, command.BusinessDate, stays, nights, noShows, command.Audit, clock.UtcNow);
        audits.Add(run);
        await unitOfWork.Commit(ct);
        return View(run, false);
    }

    private static NightAuditView View(NightAuditRun run, bool already) => new(run.BusinessDate, run.StaysProcessed, run.NightsPosted, run.NoShows, already, run.At);
}

public sealed record ListNightAuditsQuery(TenantId TenantId, DateOnly? Before, int Take);

public sealed class ListNightAuditsHandler(INightAuditRepository audits) : IQueryHandler<ListNightAuditsQuery, IReadOnlyList<NightAuditView>>
{
    public async Task<IReadOnlyList<NightAuditView>> Handle(ListNightAuditsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await audits.List(query.TenantId, query.Before, Math.Clamp(query.Take, 1, 100), ct))
            .Select(r => new NightAuditView(r.BusinessDate, r.StaysProcessed, r.NightsPosted, r.NoShows, true, r.At)).ToList();
    }
}

public sealed record ConfigureNightAuditScheduleCommand(TenantId TenantId, bool Enabled, string? RunAt, AuditContext Audit);

public sealed record GetNightAuditScheduleQuery(TenantId TenantId);

public sealed record NightAuditScheduleView(bool Enabled, string RunAt);

/// <summary>Zamanlayıcı ayarı (Spec 084 KK1): çalışma saati "HH:mm" (yerel); boşsa mevcut/varsayılan saat korunur. Her değişiklik denetime düşer.</summary>
public sealed class ConfigureNightAuditScheduleHandler(INightAuditScheduleRepository schedules, IHotelUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ConfigureNightAuditScheduleCommand>
{
    public async Task<Result> Handle(ConfigureNightAuditScheduleCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var current = await schedules.Get(command.TenantId, ct) ?? NightAuditSchedule.Default(command.TenantId);
        var runAt = current.RunAt;
        if (!string.IsNullOrWhiteSpace(command.RunAt))
        {
            if (!TimeOnly.TryParseExact(command.RunAt.Trim(), "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out runAt))
            {
                return HotelErrors.InvalidAuditRunTime;
            }
        }

        await schedules.Save(new NightAuditSchedule(command.TenantId, command.Enabled, runAt), command.Audit, clock.UtcNow, ct);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class GetNightAuditScheduleHandler(INightAuditScheduleRepository schedules) : IQueryHandler<GetNightAuditScheduleQuery, NightAuditScheduleView>
{
    public async Task<NightAuditScheduleView> Handle(GetNightAuditScheduleQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var s = await schedules.Get(query.TenantId, ct) ?? NightAuditSchedule.Default(query.TenantId);
        return new NightAuditScheduleView(s.Enabled, s.RunAt.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// Zamanlanmış gece denetimi (Spec 084 KK2-KK3): yerel saat çalışma saatini geçtiyse, son kapanan günden sonraki iş günleri (en çok bugünden önceki gün) sırayla kapatılır.
/// Çift çalışma yok: her gün için mevcut handler tenant kilidi altında çalışır ve kapanmış günü yeniden yazmaz. Bir tetikte en çok <see cref="MaxDaysPerRun"/> gün işlenir.
/// </summary>
public sealed class ScheduledNightAuditRunner(INightAuditRepository audits, ICommandHandler<RunNightAuditCommand, NightAuditView> run, IClock clock)
{
    public const int MaxDaysPerRun = 7;
    public static readonly UserId SystemActor = new(Guid.Empty);

    /// <summary>Kapatılan (yeni yazılan) iş günü sayısı; ilk hatada durur ve hatayı döner.</summary>
    public async Task<Result<int>> RunTenant(NightAuditSchedule schedule, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (!schedule.Enabled)
        {
            return 0;
        }

        var localNow = TimeZoneInfo.ConvertTime(clock.UtcNow, BusinessCalendar.TimeZone);
        if (TimeOnly.FromDateTime(localNow.DateTime) < schedule.RunAt)
        {
            return 0;
        }

        var today = clock.LocalToday();
        var last = await audits.LastClosed(schedule.TenantId, ct);
        var next = last is { } l ? l.AddDays(1) : today.AddDays(-1);
        var closed = 0;
        var examined = 0;
        for (var day = next; day < today && examined < MaxDaysPerRun; day = day.AddDays(1), examined++)
        {
            var audit = new AuditContext(SystemActor, "SCHEDULER", ReasonCode.Of("AUTO_NIGHT_AUDIT"), Guid.NewGuid());
            var result = await run.Handle(new RunNightAuditCommand(schedule.TenantId, day, audit), ct);
            if (result.IsFailure)
            {
                return result.Error;
            }

            if (!result.Value.AlreadyClosed)
            {
                closed++;
            }
        }

        return closed;
    }
}
