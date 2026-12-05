using Sgt.BuildingBlocks;

namespace Sgt.Modules.Assistant.Domain;

public enum ProposalStatus
{
    Pending,
    Confirmed,
    Cancelled,
    Failed,
}

/// <summary>
/// Asistanın işlem önerisi (Spec 049). Öneri tek başına bir şey yapmaz; yalnız öneren kullanıcı süresi içinde onaylarsa
/// işlem normal komut yoluyla yürür. Para hareketi türleri hiçbir koşulda öneri olamaz.
/// </summary>
public sealed class ActionProposal
{
    public static readonly TimeSpan TimeToLive = TimeSpan.FromMinutes(10);

    private ActionProposal(
        Guid id, TenantId tenantId, Guid sessionId, string kind, IReadOnlyDictionary<string, string> parameters, UserId proposer,
        DateTimeOffset createdAt, DateTimeOffset expiresAt, ProposalStatus status, DateTimeOffset? resolvedAt, string? failureCode)
    {
        Id = id;
        TenantId = tenantId;
        SessionId = sessionId;
        Kind = kind;
        Parameters = parameters;
        Proposer = proposer;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        Status = status;
        ResolvedAt = resolvedAt;
        FailureCode = failureCode;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid SessionId { get; }

    public string Kind { get; }

    public IReadOnlyDictionary<string, string> Parameters { get; }

    public UserId Proposer { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset ExpiresAt { get; }

    public ProposalStatus Status { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public string? FailureCode { get; private set; }

    public static Result<ActionProposal> Propose(
        Guid id, TenantId tenantId, Guid sessionId, string? kind, IReadOnlyDictionary<string, string> parameters, UserId proposer, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (ActionKinds.Check(kind) is { } error)
        {
            return error;
        }

        return new ActionProposal(id, tenantId, sessionId, kind!, parameters, proposer, at, at + TimeToLive, ProposalStatus.Pending, null, null);
    }

    public static ActionProposal Restore(
        Guid id, TenantId tenantId, Guid sessionId, string kind, IReadOnlyDictionary<string, string> parameters, UserId proposer,
        DateTimeOffset createdAt, DateTimeOffset expiresAt, ProposalStatus status, DateTimeOffset? resolvedAt, string? failureCode) =>
        new(id, tenantId, sessionId, kind, parameters, proposer, createdAt, expiresAt, status, resolvedAt, failureCode);

    /// <summary>Onay verilebilir mi: öneren kişi, beklemede, süresi dolmamış. Durumu değiştirmez.</summary>
    public Result CanResolve(UserId by, DateTimeOffset now)
    {
        if (by != Proposer)
        {
            return AssistantErrors.NotProposer;
        }

        if (Status != ProposalStatus.Pending)
        {
            return AssistantErrors.ProposalNotPending;
        }

        return now >= ExpiresAt ? AssistantErrors.ProposalExpired : Result.Success();
    }

    public Result Confirm(UserId by, DateTimeOffset now)
    {
        var can = CanResolve(by, now);
        if (can.IsFailure)
        {
            return can;
        }

        Status = ProposalStatus.Confirmed;
        ResolvedAt = now;
        return Result.Success();
    }

    public Result Cancel(UserId by, DateTimeOffset now)
    {
        if (by != Proposer)
        {
            return AssistantErrors.NotProposer;
        }

        if (Status != ProposalStatus.Pending)
        {
            return AssistantErrors.ProposalNotPending;
        }

        Status = ProposalStatus.Cancelled;
        ResolvedAt = now;
        return Result.Success();
    }

    /// <summary>Onay alındı ama yürütme iş kuralı yüzünden olmadı; neden kodu saklanır.</summary>
    public void MarkFailed(string code, DateTimeOffset now)
    {
        Status = ProposalStatus.Failed;
        ResolvedAt = now;
        FailureCode = code.Length > 100 ? code[..100] : code;
    }
}
