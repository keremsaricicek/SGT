using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Identity.Contracts;

namespace Sgt.Modules.CasinoPlayer.Application.Birthdays;

/// <summary>Doğum günü adayı. Doğum yılı taşımaz (Spec 026 KK3).</summary>
public sealed record BirthdayCandidate(Guid PlayerId, string PlayerNumber, string FirstName, string LastName, Guid? HostUserId, bool NoticeSent);

/// <summary>Doğum günü okuma ve yayın portu; olay ve bildirim satırı tek işlemde yazılır (Spec 026 KK5).</summary>
public interface IBirthdayJournal
{
    /// <summary>
    /// O gün doğum günü olanlar: ay/gün eşleşir; 29 Şubat doğumlular artık olmayan yılda 28 Şubat'ta gelir.
    /// NoticeSent: o yıl için bildirim zaten yayıldı.
    /// </summary>
    Task<IReadOnlyList<BirthdayCandidate>> On(TenantId tenantId, DateOnly date, CancellationToken ct);

    /// <summary>
    /// <c>from</c>'dan başlayan <c>days</c> günün adayları TEK sorguyla (gün sırasıyla; her gün kendi içinde soyad/ad sıralı), en çok <c>max</c> kayıt.
    /// </summary>
    Task<IReadOnlyList<(DateOnly Date, BirthdayCandidate Candidate)>> Between(TenantId tenantId, DateOnly from, int days, int max, CancellationToken ct);

    /// <summary>Olayları outbox'a ve bildirim satırlarını yazar. Aynı (oyuncu, yıl) ikinci kez yazılamaz.</summary>
    Task Publish(TenantId tenantId, int year, IReadOnlyList<PlayerBirthdayV1> events, CancellationToken ct);
}

public sealed record PublishBirthdaysCommand(TenantId TenantId, DateOnly Date, AuditContext Audit);

public sealed record BirthdaysPublished(DateOnly Date, int Published, int AlreadyPublished);

/// <summary>Günlük doğum günü işi (Spec 026 KK4–KK7). Tekrar çalıştırmak güvenlidir.</summary>
public sealed class PublishBirthdaysHandler(IBirthdayJournal journal, IClock clock) : ICommandHandler<PublishBirthdaysCommand, BirthdaysPublished>
{
    public static readonly Error DateNotAllowed = new("Player.BirthdayDateNotAllowed", "İş en çok bugün ve en fazla 366 gün öncesi için çalıştırılabilir.");

    public async Task<Result<BirthdaysPublished>> Handle(PublishBirthdaysCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var today = clock.LocalToday();
        if (command.Date > today || today.DayNumber - command.Date.DayNumber > 366)
        {
            return DateNotAllowed;
        }

        var candidates = await journal.On(command.TenantId, command.Date, ct);
        var fresh = candidates.Where(c => !c.NoticeSent).ToList();
        var events = fresh.Select(c => ToEvent(command.TenantId, c, command.Date, clock.UtcNow)).ToList();
        if (events.Count > 0)
        {
            await journal.Publish(command.TenantId, command.Date.Year, events, ct);
        }

        return new BirthdaysPublished(command.Date, events.Count, candidates.Count - events.Count);
    }

    /// <summary>(tenant, oyuncu, yıl) → aynı kimlik her zaman.</summary>
    public static Guid EventIdFor(TenantId tenantId, Guid playerId, int year) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"birthday:{tenantId.Value:N}:{playerId:N}:{year}"))[..16]);

    private static PlayerBirthdayV1 ToEvent(TenantId tenantId, BirthdayCandidate c, DateOnly date, DateTimeOffset now)
    {
        var id = EventIdFor(tenantId, c.PlayerId, date.Year);
        return new PlayerBirthdayV1(id, id, now, tenantId, c.PlayerId, c.PlayerNumber, date, c.HostUserId);
    }
}

public sealed record ListUpcomingBirthdaysQuery(TenantId TenantId, DateOnly From, int Days);

/// <summary>HostName: host personelin görünen adı; host yoksa veya kullanıcı bulunamazsa null.</summary>
public sealed record UpcomingBirthdayView(DateOnly Date, Guid PlayerId, string PlayerNumber, string FirstName, string LastName, Guid? HostUserId, string? HostName = null);

public sealed class ListUpcomingBirthdaysHandler(IBirthdayJournal journal, IUserNameQuery userNames)
    : IQueryHandler<ListUpcomingBirthdaysQuery, Result<IReadOnlyList<UpcomingBirthdayView>>>
{
    public const int MaxDays = 31;
    public const int MaxResults = 200;

    public static readonly Error InvalidRange = new("Player.BirthdayRangeInvalid", $"Gün sayısı 1 ile {MaxDays} arasında olmalıdır.");

    public async Task<Result<IReadOnlyList<UpcomingBirthdayView>>> Handle(ListUpcomingBirthdaysQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Days is < 1 or > MaxDays)
        {
            return InvalidRange;
        }

        var page = (await journal.Between(query.TenantId, query.From, query.Days, MaxResults, ct)).Take(MaxResults).ToList();
        var hostIds = page.Where(b => b.Candidate.HostUserId is not null).Select(b => b.Candidate.HostUserId!.Value).Distinct().ToList();
        var names = await userNames.DisplayNames(query.TenantId, hostIds, ct);
        return Result.Success<IReadOnlyList<UpcomingBirthdayView>>(page.Select(b => new UpcomingBirthdayView(
            b.Date, b.Candidate.PlayerId, b.Candidate.PlayerNumber, b.Candidate.FirstName, b.Candidate.LastName, b.Candidate.HostUserId,
            b.Candidate.HostUserId is { } h && names.TryGetValue(h, out var name) ? name : null)).ToList());
    }
}

/// <summary>Doğum günü eşleşme kuralı; 29 Şubat doğumlular artık olmayan yılda 28 Şubat'ta kutlanır.</summary>
public static class BirthdayRule
{
    public static bool Matches(DateOnly birthDate, DateOnly day) =>
        birthDate.Month == day.Month && birthDate.Day == day.Day
        || birthDate is { Month: 2, Day: 29 } && day is { Month: 2, Day: 28 } && !DateTime.IsLeapYear(day.Year);
}
