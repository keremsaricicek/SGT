using Sgt.BuildingBlocks;

namespace Sgt.Modules.Notifications.Domain;

public enum NotificationSeverity
{
    Info,
    Warning,
    Critical,
}

/// <summary>Contracts.NotificationKinds ile aynı küme (domain Contracts'a bağlanmaz; testle eşitlik doğrulanır).</summary>
public static class NotificationKindSet
{
    public static readonly IReadOnlyList<string> All =
        ["THRESHOLD_EXCEEDED", "APPROVAL_PENDING", "METER_DECREASE", "COUNT_VARIANCE", "JACKPOT_HIT", "ANNOUNCEMENT", "SYSTEM"];
}

public static class NotificationErrors
{
    public const int MaxTitle = 120;
    public const int MaxBody = 500;

    public static readonly Error Invalid = new("Notifications.Invalid", "Tür geçerli, başlık 1-120, gövde 1-500 karakter, önem Info/Warning/Critical olmalı; hedef tek türde verilmeli.");
    public static readonly Error NotFound = new("Notifications.NotFound", "Bildirim bulunamadı.", ErrorKind.NotFound);
    public static readonly Error DuplicateMismatch = new("Notifications.DuplicateRequestMismatch", "Bu duyuru kimliği farklı içerikle daha önce kullanıldı.", ErrorKind.Conflict);
}

/// <summary>
/// Uygulama içi bildirim (append-only; okundu bilgisi kullanıcı başına ayrı tabloda). Hedef tek kullanıcı, bir izin kodu veya tesis geneli (ikisi de boş).
/// Başlık/gövdeye kişisel veri yazılmaz.
/// </summary>
public sealed class Notification
{
    private Notification(
        Guid id, TenantId tenantId, string kind, NotificationSeverity severity, string title, string body, UserId? targetUser, string? targetPermission, string sourceKey, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Kind = kind;
        Severity = severity;
        Title = title;
        Body = body;
        TargetUser = targetUser;
        TargetPermission = targetPermission;
        SourceKey = sourceKey;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Kind { get; }

    public NotificationSeverity Severity { get; }

    public string Title { get; }

    public string Body { get; }

    public UserId? TargetUser { get; }

    public string? TargetPermission { get; }

    public string SourceKey { get; }

    public DateTimeOffset CreatedAt { get; }

    public static Result<Notification> Create(
        Guid id, TenantId tenantId, string? kind, string? severity, string? title, string? body, Guid? targetUser, string? targetPermission, string? sourceKey, DateTimeOffset now)
    {
        var k = (kind ?? string.Empty).Trim().ToUpperInvariant();
        var t = (title ?? string.Empty).Trim();
        var b = (body ?? string.Empty).Trim();
        var key = (sourceKey ?? string.Empty).Trim();
        var perm = string.IsNullOrWhiteSpace(targetPermission) ? null : targetPermission.Trim().ToLowerInvariant();
        if (!NotificationKindSet.All.Contains(k) || !Enum.TryParse<NotificationSeverity>(severity, true, out var sev) || !Enum.IsDefined(sev)
            || t.Length is < 1 or > NotificationErrors.MaxTitle || b.Length is < 1 or > NotificationErrors.MaxBody || key.Length is < 1 or > 100
            || (targetUser is not null && perm is not null) || (perm is not null && perm.Length > 100))
        {
            return NotificationErrors.Invalid;
        }

        return new Notification(id, tenantId, k, sev, t, b, targetUser is { } u ? new UserId(u) : null, perm, key, now);
    }

    public static Notification Restore(
        Guid id, TenantId tenantId, string kind, NotificationSeverity severity, string title, string body, UserId? targetUser, string? targetPermission, string sourceKey, DateTimeOffset createdAt) =>
        new(id, tenantId, kind, severity, title, body, targetUser, targetPermission, sourceKey, createdAt);

    public bool SameContent(string? title, string? body, NotificationSeverity severity) =>
        Title == (title ?? string.Empty).Trim() && Body == (body ?? string.Empty).Trim() && Severity == severity;
}
