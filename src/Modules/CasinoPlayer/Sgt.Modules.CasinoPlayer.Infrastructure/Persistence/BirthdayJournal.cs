using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.CasinoPlayer.Application.Birthdays;
using Sgt.Modules.CasinoPlayer.Contracts;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

/// <summary>Doğum günü okuması ve yayını; bildirim satırı ile outbox olayı tek SaveChanges'te yazılır.</summary>
internal sealed class BirthdayJournal(PlayerDbContext db, IntegrationEventSerializer serializer, IClock clock) : IBirthdayJournal
{
    public async Task<IReadOnlyList<BirthdayCandidate>> On(TenantId tenantId, DateOnly date, CancellationToken ct)
    {
        // (tenant, ay, gün) indeksiyle daralt; 29 Şubat doğumlular artık olmayan yılda 28 Şubat'ta gelir (ortak kural BirthdayRule).
        var month = (short)date.Month;
        var day = (short)date.Day;
        var includeLeapDay = date is { Month: 2, Day: 28 } && !DateTime.IsLeapYear(date.Year);
        var rows = await db.Players.AsNoTracking()
            .Where(p => p.TenantId == tenantId.Value && p.BirthMonth == month && (p.BirthDay == day || (includeLeapDay && p.BirthDay == 29)))
            .Select(p => new { p.Id, p.Number, p.FirstName, p.LastName, p.BirthDate, p.HostId })
            .ToListAsync(ct);
        var matched = rows.Where(r => BirthdayRule.Matches(r.BirthDate, date)).OrderBy(r => r.LastName).ThenBy(r => r.FirstName).ToList();
        var ids = matched.Select(r => r.Id).ToList();
        var sent = (await db.BirthdayNotices.AsNoTracking()
                .Where(n => n.TenantId == tenantId.Value && n.Year == date.Year && ids.Contains(n.PlayerId))
                .Select(n => n.PlayerId)
                .ToListAsync(ct))
            .ToHashSet();
        return matched.Select(r => new BirthdayCandidate(r.Id, r.Number, r.FirstName, r.LastName, r.HostId, sent.Contains(r.Id))).ToList();
    }

    public async Task Publish(TenantId tenantId, int year, IReadOnlyList<PlayerBirthdayV1> events, CancellationToken ct)
    {
        foreach (var e in events)
        {
            db.BirthdayNotices.Add(new BirthdayNoticeRow { TenantId = tenantId.Value, PlayerId = e.PlayerId, Year = year, EventId = e.EventId, PublishedAt = clock.UtcNow });
            db.Set<OutboxMessage>().Add(serializer.ToOutbox(e));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Yarışta başka çalışma aynı bildirimi yazdı; hiçbir şey yazılmadı, iş tekrar güvenle çalıştırılabilir.
            throw new ConcurrencyConflictException("Doğum günü bildirimi aynı anda başka bir çalışmada yayıldı.", ex);
        }
    }
}
