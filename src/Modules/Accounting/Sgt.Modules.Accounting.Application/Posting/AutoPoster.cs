using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Posting;

/// <summary>Askıya alma: eşleşmeyen/yazılamayan gerçek <c>suspense_items</c>'a düşer ve denetim olayı üretir (Spec 035 KK5).</summary>
public sealed class SuspenseRecorder(ISuspenseRepository suspense, IAccountingOutbox outbox, IClock clock, DeterministicIds ids)
{
    /// <summary>Askı satırının para birimi 3 harfli koddur; bozuk/bilinmeyen değer "XXX" (ISO: işlem yok) olarak saklanır, olay kaybolmaz.</summary>
    public const string UnknownCurrency = "XXX";

    public Task<bool> Exists(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct) => suspense.Exists(tenantId, sourceEventId, seq, ct);

    public static string StorableCurrency(string? currency)
    {
        var code = currency?.Trim().ToUpperInvariant();
        return code is { Length: 3 } && code.All(char.IsAsciiLetterUpper) ? code : UnknownCurrency;
    }

    public void Record(PostingBatch batch, int seq, SourceFact fact, SuspenseReason reason)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(fact);
        var at = clock.UtcNow;
        var id = ids.For(batch.TenantId, batch.SourceEventId, seq, "suspense");
        suspense.Add(SuspenseItem.Record(
            id, batch.TenantId, batch.SourceEventId, seq, fact.Key, StorableCurrency(fact.Currency), fact.Amount, fact.Description, batch.OccurredAt, reason, batch.Audit, at));
        outbox.Add(Changes.Of(batch.TenantId, batch.Audit, at, id, "SuspenseRecorded", $"{fact.Key} {reason}"));
    }
}

/// <summary>
/// Olay gerçeklerini otomatik yevmiyeyi çevirir (Spec 035 KK4-KK5). Eşleme yok / hesap geçersiz / kur yok / dönem kapalı / desteklenmeyen para birimi ise askıya alır.
/// Tekrar kararı (tenant, kaynak olay, sıra) UNIQUE anahtarına dayanır; kayıt kimliği anahtarlı HMAC'tir (<see cref="DeterministicIds"/>) ve aynı kimlikte
/// farklı türde bir yevmiye bulunursa sessizce atlanmaz, <see cref="SuspenseReason.IdConflict"/> ile askıya alınır.
/// Eşleme kararı: yürürlükteki eşleme KAYIT ANINDA uygulanır (gecikmiş/yeniden denenen olay güncel hesaplara yazılır; eski kayıtlar satırlarında hesap kodunu saklar, bozulmaz).
/// </summary>
public sealed class AutoPoster(IMappingRepository mappings, AccountValidator validator, JournalPoster poster, SuspenseRecorder recorder, DeterministicIds ids) : IAutoPoster
{
    public async Task Post(PostingBatch batch, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(batch);
        for (var seq = 0; seq < batch.Facts.Count; seq++)
        {
            if (await poster.ExistsBySource(batch.TenantId, batch.SourceEventId, seq, ct) || await recorder.Exists(batch.TenantId, batch.SourceEventId, seq, ct))
            {
                continue;
            }

            var fact = batch.Facts[seq];
            var attempt = await Prepare(batch, seq, fact, null, ct);
            if (attempt.Journal is { } journal)
            {
                poster.Store(journal, batch.Audit);
            }
            else
            {
                recorder.Record(batch, seq, fact, attempt.Failure!.Value);
            }
        }
    }

    /// <summary>
    /// Tek gerçeği yevmiyeye KURAR ama saklamaz (saklama çağırana aittir: <see cref="JournalPoster.Store(Journal, AuditContext)"/>); başarısızsa nedeni döner.
    /// entryDate null ise olayın iş günü kullanılır.
    /// </summary>
    public async Task<(Journal? Journal, SuspenseReason? Failure)> Prepare(PostingBatch batch, int seq, SourceFact fact, DateOnly? entryDate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(fact);
        var currency = fact.Currency?.Trim().ToUpperInvariant();
        if (!SupportedCurrencies.IsSupported(currency))
        {
            return (null, SuspenseReason.UnsupportedCurrency);
        }

        var mapping = await mappings.Active(batch.TenantId, fact.Key, ct);
        if (mapping is null)
        {
            return (null, SuspenseReason.Unmapped);
        }

        var split = mapping.Split(currency!, fact.Amount);
        if (split.IsFailure)
        {
            return (null, SuspenseReason.InvalidAmount);
        }

        if (await validator.EnsureActive(batch.TenantId, split.Value.Select(l => l.AccountCode), ct) is not null)
        {
            return (null, SuspenseReason.AccountInvalid);
        }

        var id = ids.For(batch.TenantId, batch.SourceEventId, seq, "journal");
        if (await poster.Find(batch.TenantId, id, ct) is not null)
        {
            return (null, SuspenseReason.IdConflict);
        }

        var date = entryDate ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(batch.OccurredAt, BusinessCalendar.TimeZone).DateTime);
        var built = await poster.Build(
            new PostingRequest(id, batch.TenantId, date, fact.Description, JournalSource.Auto, fact.Key, batch.SourceEventId, seq, split.Value, batch.OccurredAt, batch.Audit),
            ct);
        if (built.IsSuccess)
        {
            return (built.Value, null);
        }

        return (null, built.Error.Code switch
        {
            "Accounting.PeriodClosed" => SuspenseReason.PeriodClosed,
            "Accounting.RateMissing" => SuspenseReason.RateMissing,
            "Accounting.InvalidAmount" => SuspenseReason.InvalidAmount,
            "Accounting.UnsupportedCurrency" => SuspenseReason.UnsupportedCurrency,
            _ => SuspenseReason.AccountInvalid,
        });
    }
}
