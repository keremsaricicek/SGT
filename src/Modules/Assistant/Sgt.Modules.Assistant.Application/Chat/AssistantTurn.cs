using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Actions;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Application.Chat;

public sealed record ProposalOffer(Guid Id, string Kind, string Summary, DateTimeOffset ExpiresAt);

public sealed record TurnResult(string Text, ProposalOffer? Proposal);

/// <summary>
/// Bir kullanıcı mesajının tur döngüsü (Spec 048). Model adım önerir; araç çağrısı beyaz listeden, kullanıcının yetkisiyle yürür;
/// araç çıktısı modele yalnız güvenilmeyen veri olarak döner. Araç çıktısı alındıktan sonra işlem önerisi kabul edilmez (KK6).
/// </summary>
public sealed class AssistantTurn(ILocalModel model, ToolRunner tools, ProposalService proposals, IClock clock)
{
    public const int MaxToolSteps = 3;
    public const int MaxHistoryMessages = 20;
    public const int MaxAnswerLength = 4000;
    public const string TooManyStepsText = "Bu soru için çok fazla adım gerekti; lütfen daha dar sorun.";
    public const string TaintedProposalText = "Araç çıktısından sonra işlem önerilemez; isteğinizi ayrı bir mesajla yazın.";
    public const string UnknownStepText = "Bunu şu an yapamıyorum.";

    /// <summary>Kullanıcı mesajını oturuma ekler (önce), ardından modeli döngüye sokar.</summary>
    public async Task<Result<TurnResult>> Run(AssistantSession session, AuditContext audit, string message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(audit);
        var history = session.Messages.Where(m => m.Role != ChatRole.Tool).TakeLast(MaxHistoryMessages).ToList();
        var appended = session.AppendUser(message, clock.UtcNow);
        if (appended.IsFailure)
        {
            return appended.Error;
        }

        return await Loop(session, audit, message, history, ct);
    }

    private async Task<Result<TurnResult>> Loop(AssistantSession session, AuditContext audit, string message, List<ChatMessage> history, CancellationToken ct)
    {
        var data = new List<UntrustedToolData>();
        var toolSteps = 0;
        while (true)
        {
            var step = await model.Next(new ModelInput(message, history, data.ToList()), ct);
            switch (step)
            {
                case FinalAnswer final:
                    return Answer(final.Text);

                case ToolCallStep call:
                    if (toolSteps++ >= MaxToolSteps)
                    {
                        return Answer(TooManyStepsText);
                    }

                    var run = await tools.Run(session.TenantId, session.Id, audit, call.ToolName, call.Arguments, ct);
                    if (run.Outcome != ToolOutcome.Succeeded)
                    {
                        return Answer(run.Text);
                    }

                    var wrapped = UntrustedData.From(call.ToolName, run.Text);
                    data.Add(wrapped);
                    session.AppendToolOutput(wrapped.Text, clock.UtcNow);
                    break;

                case ProposeActionStep propose:
                    if (data.Count > 0)
                    {
                        return Answer(TaintedProposalText);
                    }

                    var proposal = await proposals.Propose(session.TenantId, session.Id, audit, propose, ct);
                    if (proposal.IsFailure)
                    {
                        return Answer(proposal.Error.Message);
                    }

                    return new TurnResult(
                        Trim($"{propose.Summary} Onaylıyor musunuz?"),
                        new ProposalOffer(proposal.Value.Id, proposal.Value.Kind, propose.Summary, proposal.Value.ExpiresAt));

                default:
                    return Answer(UnknownStepText);
            }
        }
    }

    private static TurnResult Answer(string text) => new(Trim(text), null);

    private static string Trim(string text) => text.Length > MaxAnswerLength ? text[..MaxAnswerLength] : text;
}
