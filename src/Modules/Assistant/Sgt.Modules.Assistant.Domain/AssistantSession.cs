using Sgt.BuildingBlocks;

namespace Sgt.Modules.Assistant.Domain;

public enum ChatRole
{
    User,
    Assistant,
    Tool,
}

/// <summary>Oturum mesajı. Tool rolü araç çıktısıdır: güvenilmeyen VERİdir, talimat değildir (Spec 048 KK6).</summary>
public sealed record ChatMessage(ChatRole Role, string Content, DateTimeOffset At);

/// <summary>
/// Bir kullanıcının asistanla oturumu. Geçmiş kişisel veridir (Spec 048 KK9): yalnız sahibi görür ve siler; saklama süresi dolunca temizlenir.
/// Mesajlar yalnız eklenir; oturumda en çok <see cref="MaxMessages"/> mesaj tutulur.
/// </summary>
public sealed class AssistantSession
{
    public const int MaxMessageLength = 2000;
    public const int MaxMessages = 200;
    public const int MaxStoredToolOutputLength = 4000;

    private readonly List<ChatMessage> _messages;
    private int _persistedCount;

    private AssistantSession(Guid id, TenantId tenantId, UserId userId, DateTimeOffset startedAt, DateTimeOffset lastActivityAt, List<ChatMessage> messages)
    {
        Id = id;
        TenantId = tenantId;
        UserId = userId;
        StartedAt = startedAt;
        LastActivityAt = lastActivityAt;
        _messages = messages;
        _persistedCount = messages.Count;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public UserId UserId { get; }

    public DateTimeOffset StartedAt { get; }

    public DateTimeOffset LastActivityAt { get; private set; }

    public IReadOnlyList<ChatMessage> Messages => _messages;

    /// <summary>Kayda henüz yazılmamış mesajlar (depo yalnız bunları ekler).</summary>
    public IReadOnlyList<ChatMessage> NewMessages => _messages.Skip(_persistedCount).ToList();

    /// <summary>Oturum bu istekte başlatıldı (kayda henüz yazılmadı).</summary>
    public bool IsNew { get; private init; }

    public static AssistantSession Start(Guid id, TenantId tenantId, UserId userId, DateTimeOffset at) =>
        new(id, tenantId, userId, at, at, []) { IsNew = true };

    public static AssistantSession Restore(Guid id, TenantId tenantId, UserId userId, DateTimeOffset startedAt, DateTimeOffset lastActivityAt, IEnumerable<ChatMessage> messages) =>
        new(id, tenantId, userId, startedAt, lastActivityAt, messages.ToList());

    public static Result<string> ValidateUserMessage(string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxMessageLength ? AssistantErrors.MessageRequired : trimmed;
    }

    public Result AppendUser(string text, DateTimeOffset at) => Append(ChatRole.User, text, at);

    public Result AppendAssistant(string text, DateTimeOffset at) => Append(ChatRole.Assistant, text, at);

    public Result AppendToolOutput(string text, DateTimeOffset at) =>
        Append(ChatRole.Tool, text.Length > MaxStoredToolOutputLength ? text[..MaxStoredToolOutputLength] : text, at);

    private Result Append(ChatRole role, string text, DateTimeOffset at)
    {
        if (_messages.Count >= MaxMessages)
        {
            return AssistantErrors.SessionFull;
        }

        _messages.Add(new ChatMessage(role, text, at));
        LastActivityAt = at;
        return Result.Success();
    }
}
