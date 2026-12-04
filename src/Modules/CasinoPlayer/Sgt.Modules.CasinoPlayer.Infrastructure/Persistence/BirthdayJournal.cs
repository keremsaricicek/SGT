using System.Linq.Expressions;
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

    public async Task<IReadOnlyList<(DateOnly Date, BirthdayCandidate Candidate)>> Between(TenantId tenantId, DateOnly from, int days, int max, CancellationToken ct)
    {
        var dates = Enumerable.Range(0, days).Select(from.AddDays).ToList();

        // Ay başına tek gün aralığı: (tenant, ay, gün) indeksiyle daralır. Artık olmayan yılda 28 Şubat aralığı 29'u da kapsar (BirthdayRule).
        var ranges = dates.GroupBy(d => d.Month)
            .Select(g => (Month: (short)g.Key,
                First: (short)g.Min(d => d.Day),
                Last: (short)(g.Max(d => d.Day) + (g.Key == 2 && g.Any(d => d.Day == 28 && !DateTime.IsLeapYear(d.Year)) ? 1 : 0))))
            .ToList();
        var tenant = tenantId.Value;
        var predicate = ranges
            .Select(r => (Expression<Func<PlayerRow, bool>>)(p => p.BirthMonth == r.Month && p.BirthDay >= r.First && p.BirthDay <= r.Last))
            .Aggregate(OrElse);
        var rows = await db.Players.AsNoTracking().Where(p => p.TenantId == tenant).Where(predicate)
            .Select(p => new { p.Id, p.Number, p.FirstName, p.LastName, p.BirthDate, p.HostId })
            .ToListAsync(ct);

        var years = dates.Select(d => d.Year).Distinct().ToList();
        var ids = rows.Select(r => r.Id).ToList();
        var sent = (await db.BirthdayNotices.AsNoTracking()
                .Where(n => n.TenantId == tenant && years.Contains(n.Year) && ids.Contains(n.PlayerId))
                .Select(n => new { n.PlayerId, n.Year })
                .ToListAsync(ct))
            .Select(n => (n.PlayerId, n.Year))
            .ToHashSet();

        return dates
            .SelectMany(date => rows.Where(r => BirthdayRule.Matches(r.BirthDate, date)).OrderBy(r => r.LastName).ThenBy(r => r.FirstName)
                .Select(r => (date, new BirthdayCandidate(r.Id, r.Number, r.FirstName, r.LastName, r.HostId, sent.Contains((r.Id, date.Year))))))
            .Take(max)
            .ToList();
    }

    private static Expression<Func<PlayerRow, bool>> OrElse(Expression<Func<PlayerRow, bool>> left, Expression<Func<PlayerRow, bool>> right)
    {
        var parameter = left.Parameters[0];
        var body = Expression.OrElse(left.Body, new ParameterReplacer(right.Parameters[0], parameter).Visit(right.Body));
        return Expression.Lambda<Func<PlayerRow, bool>>(body, parameter);
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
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
