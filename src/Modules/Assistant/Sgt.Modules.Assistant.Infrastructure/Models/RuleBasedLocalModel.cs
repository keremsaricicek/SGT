using System.Globalization;
using System.Text.RegularExpressions;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Infrastructure.Models;

/// <summary>
/// Kural tabanlı yerel model adaptörü (Spec 048 KK2): anahtar kelimelerle niyet bulur; dış servis çağırmaz. Gerçek yerel model (GPU'lu sunucu)
/// aynı <see cref="ILocalModel"/> portuna sonra takılır. Araç çıktısı yalnız özetlenip gösterilir; çıktıdaki hiçbir metin niyet olarak okunmaz.
/// </summary>
internal sealed partial class RuleBasedLocalModel : ILocalModel
{
    public const string HelpText = "Şunları sorabilirsiniz: 'bugünün özeti', 'salon durumu', 'oyuncu <kimlik> durumu' veya 'konaklama oyuncu <kimlik> 2026-12-20 2026-12-22 kişi 2'.";

    private static readonly CultureInfo Turkish = new("tr-TR");

    public Task<ModelStep> Next(ModelInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.UntrustedData.Count > 0)
        {
            return Task.FromResult<ModelStep>(new FinalAnswer(input.UntrustedData[^1].Text));
        }

        var text = input.UserMessage.ToLower(Turkish);
        var guid = GuidPattern().Match(text);
        if (text.Contains("konaklama", StringComparison.Ordinal))
        {
            return Task.FromResult(StayProposal(text, guid));
        }

        if (text.Contains("oyuncu", StringComparison.Ordinal) && guid.Success)
        {
            return Task.FromResult<ModelStep>(new ToolCallStep(AssistantTools.PlayerStatus, new Dictionary<string, string> { ["playerId"] = guid.Value }));
        }

        if (text.Contains("özet", StringComparison.Ordinal) || text.Contains("ozet", StringComparison.Ordinal))
        {
            return Task.FromResult<ModelStep>(new ToolCallStep(AssistantTools.DailySummary, new Dictionary<string, string>()));
        }

        if (text.Contains("salon", StringComparison.Ordinal) || text.Contains("masa", StringComparison.Ordinal) || text.Contains("slot", StringComparison.Ordinal))
        {
            return Task.FromResult<ModelStep>(new ToolCallStep(AssistantTools.LiveFloor, new Dictionary<string, string>()));
        }

        return Task.FromResult<ModelStep>(new FinalAnswer(HelpText));
    }

    private static ModelStep StayProposal(string text, Match guid)
    {
        var dates = DatePattern().Matches(text);
        if (!guid.Success || dates.Count < 2)
        {
            return new FinalAnswer(HelpText);
        }

        var guests = GuestsPattern().Match(text) is { Success: true } g ? g.Groups[1].Value : "1";
        var parameters = new Dictionary<string, string>
        {
            ["playerId"] = guid.Value, ["checkIn"] = dates[0].Value, ["checkOut"] = dates[1].Value, ["guests"] = guests,
        };
        return new ProposeActionStep(StayKind, parameters, $"Oyuncu için {dates[0].Value} - {dates[1].Value} arası {guests} kişilik konaklama talebi açılsın.");
    }

    private const string StayKind = ActionKinds.StayRequestCreate;

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", RegexOptions.CultureInvariant, 200)]
    private static partial Regex GuidPattern();

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}", RegexOptions.CultureInvariant, 200)]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"ki[sş]i\s+(\d{1,2})", RegexOptions.CultureInvariant, 200)]
    private static partial Regex GuestsPattern();
}
