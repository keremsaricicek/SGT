using System.Diagnostics.CodeAnalysis;
using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Application.Chat;

/// <summary>Kullanıcı asistana mesaj gönderir (Spec 048 KK1). SessionId boşsa yeni oturum açılır; oturum yalnız sahibine aittir.</summary>
public sealed record AskAssistantCommand(TenantId TenantId, Guid? SessionId, string Message, AuditContext Audit);

public sealed record AssistantReply(Guid SessionId, string Text, ProposalOffer? Proposal);

public sealed class AskAssistantHandler(IAssistantSessionRepository sessions, AssistantTurn turn, IRateLimiter limiter, IAssistantUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<AskAssistantCommand, AssistantReply>
{
    [SuppressMessage("Design", "CA1031", Justification = "Model hatası kullanıcıya düzgün yanıt olarak döner; o ana kadarki araç günlüğü ve denetim yine de yazılır.")]
    public async Task<Result<AssistantReply>> Handle(AskAssistantCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var message = AssistantSession.ValidateUserMessage(command.Message);
        if (message.IsFailure)
        {
            return message.Error;
        }

        var user = command.Audit.Actor;
        if (!limiter.TryAcquire(command.TenantId, user))
        {
            return AssistantErrors.RateLimited;
        }

        var now = clock.UtcNow;
        AssistantSession session;
        if (command.SessionId is { } id)
        {
            var existing = await sessions.Get(command.TenantId, user, id, ct);
            if (existing is null)
            {
                return AssistantErrors.SessionNotFound;
            }

            session = existing;
        }
        else
        {
            session = AssistantSession.Start(Guid.NewGuid(), command.TenantId, user, now);
        }

        Result<TurnResult> turned;
        try
        {
            turned = await turn.Run(session, command.Audit, message.Value, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            turned = new TurnResult(AssistantErrors.ModelUnavailable.Message, null);
        }

        if (turned.IsFailure)
        {
            return turned.Error;
        }

        var result = turned.Value;
        session.AppendAssistant(result.Text, clock.UtcNow);
        if (session.IsNew)
        {
            sessions.Add(session);
        }
        else
        {
            sessions.SaveNewMessages(session);
        }

        await unitOfWork.Commit(ct);
        return new AssistantReply(session.Id, result.Text, result.Proposal);
    }
}

public sealed record ListSessionsQuery(TenantId TenantId, UserId UserId, int Limit);

public sealed class ListSessionsHandler(IAssistantSessionRepository sessions) : IQueryHandler<ListSessionsQuery, IReadOnlyList<SessionSummary>>
{
    public const int MaxLimit = 50;

    public Task<IReadOnlyList<SessionSummary>> Handle(ListSessionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return sessions.List(query.TenantId, query.UserId, Math.Clamp(query.Limit <= 0 ? 20 : query.Limit, 1, MaxLimit), ct);
    }
}

public sealed record GetSessionQuery(TenantId TenantId, UserId UserId, Guid SessionId);

public sealed record SessionView(Guid Id, DateTimeOffset StartedAt, IReadOnlyList<ChatMessage> Messages);

public sealed class GetSessionHandler(IAssistantSessionRepository sessions) : IQueryHandler<GetSessionQuery, Result<SessionView>>
{
    public async Task<Result<SessionView>> Handle(GetSessionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var session = await sessions.Get(query.TenantId, query.UserId, query.SessionId, ct);
        return session is null
            ? AssistantErrors.SessionNotFound
            : new SessionView(session.Id, session.StartedAt, session.Messages.Where(m => m.Role != ChatRole.Tool).ToList());
    }
}

/// <summary>Kullanıcı kendi oturumunu siler (Spec 048 KK9). Başkasının oturumu "bulunamadı" döner.</summary>
public sealed record DeleteSessionCommand(TenantId TenantId, UserId UserId, Guid SessionId);

public sealed class DeleteSessionHandler(IAssistantSessionRepository sessions) : ICommandHandler<DeleteSessionCommand>
{
    public async Task<Result> Handle(DeleteSessionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await sessions.Delete(command.TenantId, command.UserId, command.SessionId, ct) ? Result.Success() : AssistantErrors.SessionNotFound;
    }
}

/// <summary>
/// Saklama süresi dolan oturumları ve çözülmüş/süresi dolmuş önerileri temizler (Spec 048 KK9). Kesim iş gününden bağımsız,
/// "şimdi − saklama süresi"dir; aynı gün ikinci çalıştırma yeni silinecek bir şey bulamaz (etkisiz). Partiler halinde siler.
/// </summary>
public sealed record PurgeHistoryCommand(TenantId TenantId);

public sealed record PurgeHistoryResult(int Sessions, int Proposals);

public sealed class PurgeHistoryHandler(IAssistantSessionRepository sessions, IProposalRepository proposals, AssistantSettings settings, IClock clock)
    : ICommandHandler<PurgeHistoryCommand, PurgeHistoryResult>
{
    public async Task<Result<PurgeHistoryResult>> Handle(PurgeHistoryCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var cutoff = clock.UtcNow.AddDays(-Math.Max(1, settings.HistoryRetentionDays));
        var deletedSessions = 0;
        var deletedProposals = 0;
        int batch;
        do
        {
            batch = await sessions.PurgeInactiveBefore(command.TenantId, cutoff, AssistantSettings.PurgeBatchSize, ct);
            deletedSessions += batch;
        }
        while (batch == AssistantSettings.PurgeBatchSize);

        do
        {
            batch = await proposals.PurgeBefore(command.TenantId, cutoff, AssistantSettings.PurgeBatchSize, ct);
            deletedProposals += batch;
        }
        while (batch == AssistantSettings.PurgeBatchSize);

        return new PurgeHistoryResult(deletedSessions, deletedProposals);
    }
}

/// <summary>Sesli komut (Spec 050 KK7): çevirici kayıtlıysa metin normal mesaj akışına girer; değilse etkin değil. Adaptör yoktur.</summary>
public sealed record AskByVoiceCommand(TenantId TenantId, Guid? SessionId, ReadOnlyMemory<byte> Audio, string Locale, AuditContext Audit);

public sealed class AskByVoiceHandler(ICommandHandler<AskAssistantCommand, AssistantReply> ask, IVoiceTranscriber? transcriber = null)
    : ICommandHandler<AskByVoiceCommand, AssistantReply>
{
    public async Task<Result<AssistantReply>> Handle(AskByVoiceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (transcriber is null)
        {
            return AssistantErrors.VoiceUnavailable;
        }

        var text = await transcriber.Transcribe(command.Audio, command.Locale, ct);
        return text.IsFailure ? text.Error : await ask.Handle(new AskAssistantCommand(command.TenantId, command.SessionId, text.Value, command.Audit), ct);
    }
}
