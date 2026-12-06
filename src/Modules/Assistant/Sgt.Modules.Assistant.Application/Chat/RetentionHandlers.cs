using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Contracts;

namespace Sgt.Modules.Assistant.Application.Chat;

/// <summary>Belge imha / maskeleme işi (Spec 054 KK3): partiler halinde, tekrar çalıştırması etkisiz; değer kayıtları silinmez.</summary>
public sealed record RunRetentionCommand(TenantId TenantId, AuditContext Audit);

public sealed record RunRetentionResult(int StayNotesMasked, int ToolCallsMasked);

public sealed class RunRetentionHandler(IRetentionMasker masker, AssistantSettings settings, IAssistantOutbox outbox, IAssistantUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RunRetentionCommand, RunRetentionResult>
{
    public async Task<Result<RunRetentionResult>> Handle(RunRetentionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = clock.UtcNow;
        var notes = await Drain((batch, token) => masker.MaskStayNotes(command.TenantId, now.AddMonths(-Math.Max(1, settings.StayNoteRetentionMonths)), batch, token), ct);
        var calls = settings.ToolCallRetentionMonths is { } months and > 0
            ? await Drain((batch, token) => masker.MaskToolCallArguments(command.TenantId, now.AddMonths(-months), batch, token), ct)
            : 0;
        if (notes + calls > 0)
        {
            outbox.Add(new AssistantRetentionRunV1(Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, notes, calls));
            await unitOfWork.Commit(ct);
        }

        return new RunRetentionResult(notes, calls);
    }

    private static async Task<int> Drain(Func<int, CancellationToken, Task<int>> step, CancellationToken ct)
    {
        var total = 0;
        int batch;
        do
        {
            batch = await step(AssistantSettings.PurgeBatchSize, ct);
            total += batch;
        }
        while (batch == AssistantSettings.PurgeBatchSize);

        return total;
    }
}
