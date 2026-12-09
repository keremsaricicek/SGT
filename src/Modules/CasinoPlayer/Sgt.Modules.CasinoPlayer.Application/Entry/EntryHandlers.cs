using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Entry;

/// <summary>CardNumber verilmezse okuyucudan okunur (UseReader). İkisi de yoksa doğrulama hatası.</summary>
public sealed record CheckEntryCommand(TenantId TenantId, string? CardNumber, bool UseReader, AuditContext Audit);

/// <summary>Kapı ekranı sonucu: ad ve numara görevliye gösterilir; belge bilgisi yoktur.</summary>
public sealed record EntryResult(
    string Decision, string? DenyReason, IReadOnlyList<string> Warnings, Guid? PlayerId, string? PlayerNumber, string? FirstName, string? LastName);

/// <summary>Giriş kontrolü (Spec 023). Kart elle veya okuyucudan gelir; karar <see cref="EntryPolicy"/>'den.</summary>
public sealed class CheckEntryHandler(
    IPlayerRepository players, IPlayerUnitOfWork unitOfWork, IEntrySettingsStore settings, ICardReader reader, IClock clock)
    : ICommandHandler<CheckEntryCommand, EntryResult>
{
    public static readonly Error CardRequired = new("Player.EntryCardRequired", "Kart numarası girilmeli veya okuyucudan okunmalıdır.");

    public async Task<Result<EntryResult>> Handle(CheckEntryCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var number = await ResolveCard(command, ct);
        if (number.IsFailure)
        {
            return number.Error;
        }

        var player = await players.FindByActiveCard(command.TenantId, number.Value, ct);
        var now = clock.UtcNow;
        var outcome = EntryPolicy.Evaluate(player, await settings.MinimumAge(command.TenantId, ct), clock.LocalToday(), now);
        if (player is null)
        {
            return new EntryResult(outcome.Decision.ToString(), outcome.Reason?.ToString(), outcome.Warnings, null, null, null, null);
        }

        player.RecordEntry(outcome, command.Audit, now);
        await unitOfWork.Commit(ct);
        return new EntryResult(
            outcome.Decision.ToString(), outcome.Reason?.ToString(), outcome.Warnings,
            player.Id.Value, player.Number.Value, player.Details.FirstName, player.Details.LastName);
    }

    private async Task<Result<CardNumber>> ResolveCard(CheckEntryCommand command, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(command.CardNumber))
        {
            return CardNumber.Parse(command.CardNumber);
        }

        if (!command.UseReader)
        {
            return CardRequired;
        }

        var read = await reader.Read(command.Audit.Terminal, ct);
        return read.IsFailure ? read.Error : CardNumber.Parse(read.Value.CardNumber);
    }
}

public sealed record EntrySettingsView(int MinimumAge);

public sealed record GetEntrySettingsQuery(TenantId TenantId);

public sealed class GetEntrySettingsHandler(IEntrySettingsStore settings) : IQueryHandler<GetEntrySettingsQuery, EntrySettingsView>
{
    public async Task<EntrySettingsView> Handle(GetEntrySettingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new EntrySettingsView(await settings.MinimumAge(query.TenantId, ct));
    }
}

public sealed record SetEntryMinimumAgeCommand(TenantId TenantId, int MinimumAge, AuditContext Audit);

/// <summary>Asgari giriş yaşını değiştirir; önce/sonra değeri denetime düşer (Spec 023 KK8).</summary>
public sealed class SetEntryMinimumAgeHandler(IEntrySettingsStore settings, IClock clock) : ICommandHandler<SetEntryMinimumAgeCommand>
{
    public async Task<Result> Handle(SetEntryMinimumAgeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.MinimumAge is < EntryPolicy.LowestMinimumAge or > EntryPolicy.HighestMinimumAge)
        {
            return EntryPolicy.MinimumAgeOutOfRange;
        }

        var previous = await settings.MinimumAge(command.TenantId, ct);
        var change = new EntrySettingsChangedV1(
            Guid.NewGuid(), command.Audit.CorrelationId, clock.UtcNow, command.TenantId, command.Audit, previous, command.MinimumAge);
        await settings.Change(command.TenantId, command.MinimumAge, change, ct);
        return Result.Success();
    }
}
