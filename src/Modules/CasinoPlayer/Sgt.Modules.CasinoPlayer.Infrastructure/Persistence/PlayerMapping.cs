using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

/// <summary>Domain ↔ satır çevirisi; şifreleme burada yapılır.</summary>
internal sealed class PlayerMapping(IPersonalDataProtector protector)
{
    public string DocumentIndex(DocumentType type, string number) => protector.BlindIndex($"{type}:{number}");

    public Player ToDomain(PlayerRow row) =>
        Player.Restore(
            new PlayerId(row.Id),
            new TenantId(row.TenantId),
            PlayerNumber.Restore(row.Number),
            new PlayerDetails(
                row.FirstName,
                row.LastName,
                row.BirthDate,
                row.Nationality,
                Enum.Parse<DocumentType>(row.DocumentType),
                protector.Unprotect(row.DocumentCipher),
                row.PhoneCipher is null ? null : protector.Unprotect(row.PhoneCipher)),
            row.Cards.Select(c => PlayerCard.Restore(CardNumber.Parse(c.Number).Value, c.IssuedAt, c.CancelledAt)),
            row.Restrictions.Select(r => PlayerRestriction.Restore(
                r.Id, Enum.Parse<RestrictionType>(r.Type), r.Note, r.Until, new UserId(r.AddedBy), r.AddedAt,
                r.RemovedBy is { } by ? new UserId(by) : null, r.RemovedAt)),
            row.HostId is { } host ? new UserId(host) : null,
            row.Documents.Select(d => PlayerDocument.Restore(
                d.Id, Enum.Parse<PlayerDocumentKind>(d.Kind), protector.Unprotect(d.FileNameCipher), d.ContentType, d.SizeBytes, d.Sha256,
                d.StorageKey, new UserId(d.UploadedBy), d.UploadedAt, d.ArchivedBy is { } by ? new UserId(by) : null, d.ArchivedAt)),
            new PlayerPreferences(row.PrefDrink, row.PrefTable, row.PrefDealer, Enum.Parse<SmokingPreference>(row.PrefSmoking), row.PrefNotesCipher is null ? null : protector.Unprotect(row.PrefNotesCipher)));

    public void CopyTo(Player player, PlayerRow row)
    {
        var d = player.Details;
        row.Id = player.Id.Value;
        row.TenantId = player.TenantId.Value;
        row.Number = player.Number.Value;
        row.FirstName = d.FirstName;
        row.LastName = d.LastName;
        row.BirthDate = d.BirthDate;
        (row.BirthMonth, row.BirthDay) = ((short)d.BirthDate.Month, (short)d.BirthDate.Day);
        row.Nationality = d.Nationality;
        row.DocumentType = d.DocumentType.ToString();
        row.DocumentIndex = DocumentIndex(d.DocumentType, d.DocumentNumber);
        row.DocumentCipher = protector.Protect(d.DocumentNumber);
        row.PhoneCipher = d.Phone is null ? null : protector.Protect(d.Phone);
        row.HostId = player.HostId?.Value;
        var prefs = player.Preferences;
        (row.PrefDrink, row.PrefTable, row.PrefDealer, row.PrefSmoking) =
            (prefs.Drink, prefs.Table, prefs.Dealer, prefs.Smoking.ToString());
        row.PrefNotesCipher = prefs.Notes is null ? null : protector.Protect(prefs.Notes);

        foreach (var card in player.Cards)
        {
            var cardRow = row.Cards.SingleOrDefault(c => c.Number == card.Number.Value);
            if (cardRow is null)
            {
                row.Cards.Add(new PlayerCardRow
                {
                    Id = Guid.NewGuid(), TenantId = row.TenantId, PlayerId = row.Id, Number = card.Number.Value, IssuedAt = card.IssuedAt,
                    CancelledAt = card.CancelledAt,
                });
            }
            else
            {
                cardRow.CancelledAt = card.CancelledAt;
            }
        }

        foreach (var document in player.Documents)
        {
            var documentRow = row.Documents.SingleOrDefault(d => d.Id == document.Id);
            if (documentRow is null)
            {
                row.Documents.Add(new PlayerDocumentRow
                {
                    Id = document.Id, TenantId = row.TenantId, PlayerId = row.Id, Kind = document.Kind.ToString(),
                    FileNameCipher = protector.Protect(document.FileName), ContentType = document.ContentType, SizeBytes = document.SizeBytes,
                    Sha256 = document.Sha256, StorageKey = document.StorageKey, UploadedBy = document.UploadedBy.Value, UploadedAt = document.UploadedAt,
                    ArchivedBy = document.ArchivedBy?.Value, ArchivedAt = document.ArchivedAt,
                });
            }
            else
            {
                documentRow.ArchivedBy = document.ArchivedBy?.Value;
                documentRow.ArchivedAt = document.ArchivedAt;
            }
        }

        foreach (var restriction in player.Restrictions)
        {
            var restrictionRow = row.Restrictions.SingleOrDefault(r => r.Id == restriction.Id);
            if (restrictionRow is null)
            {
                row.Restrictions.Add(new PlayerRestrictionRow
                {
                    Id = restriction.Id, PlayerId = row.Id, Type = restriction.Type.ToString(), Note = restriction.Note, Until = restriction.Until,
                    AddedBy = restriction.AddedBy.Value, AddedAt = restriction.AddedAt,
                    RemovedBy = restriction.RemovedBy?.Value, RemovedAt = restriction.RemovedAt,
                });
            }
            else
            {
                restrictionRow.RemovedBy = restriction.RemovedBy?.Value;
                restrictionRow.RemovedAt = restriction.RemovedAt;
            }
        }
    }

    public static PlayerHistoryRow ToHistory(Player player, PlayerChange change) => new()
    {
        Id = change.Id,
        TenantId = player.TenantId.Value,
        PlayerId = player.Id.Value,
        Kind = change.Kind.ToString(),
        Detail = change.Detail,
        Actor = change.Audit.Actor.Value,
        Terminal = change.Audit.Terminal,
        ReasonCode = change.Audit.Reason.Value,
        CorrelationId = change.Audit.CorrelationId,
        OccurredAt = change.OccurredAt,
    };

    public static PlayerChangedV1 ToEvent(Player player, PlayerChange change) => new(
        change.Id, change.Audit.CorrelationId, change.OccurredAt, player.TenantId, change.Audit,
        player.Id.Value, player.Number.Value, change.Kind.ToString(), change.Detail);
}
