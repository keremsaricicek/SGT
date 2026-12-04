using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Posting;

/// <summary>Askıya alma: eşleşmeyen/yazılamayan gerçek <c>suspense_items</c>'a düşer ve denetim olayı üretir (Spec 035 KK5).</summary>
public sealed class SuspenseRecorder(ISuspenseRepository suspense, IAccountingOutbox outbox, IClock clock)
{
    public Task<bool> Exists(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct) => suspense.Exists(tenantId, sourceEventId, seq, ct);

    public void Record(PostingBatch batch, int seq, SourceFact fact, SuspenseReason reason)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(fact);
        var at = clock.UtcNow;
        var id = DeterministicId.For(batch.SourceEventId, seq, "S");
        suspense.Add(SuspenseItem.Record(
            id, batch.TenantId, batch.SourceEventId, seq, fact.Key, fact.Currency, fact.Amount, fact.Description, batch.OccurredAt, reason, batch.Audit, at));
        outbox.Add(Changes.Of(batch.TenantId, batch.Audit, at, id, "SuspenseRecorded", $"{fact.Key} {reason}"));
    }
}

/// <summary>
/// Olay gerçeklerini otomatik yevmiyeye çevirir (Spec 035 KK4-KK5). Eşleme yok / hesap geçersiz / kur yok / dönem kapalı ise askıya alır.
/// Kayıt kimliği (olay kimliği + sıra) deterministiktir; tekrar işleme çift kayıt üretmez.
/// </summary>
public sealed class AutoPoster(IMappingRepository mappings, AccountValidator validator, JournalPoster poster, SuspenseRecorder recorder) : IAutoPoster
{
    public async Task Post(PostingBatch batch, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(batch);
        for (var seq = 0; seq < batch.Facts.Count; seq++)
        {
            var id = DeterministicId.For(batch.SourceEventId, seq, "J");
            if (await poster.Find(batch.TenantId, id, ct) is not null || await recorder.Exists(batch.TenantId, batch.SourceEventId, seq, ct))
            {
                continue;
            }

            var fact = batch.Facts[seq];
            var attempt = await Attempt(batch, seq, fact, null, ct);
            if (attempt.Failure is { } reason)
            {
                recorder.Record(batch, seq, fact, reason);
            }
        }
    }

    /// <summary>Tek gerçeği yazmayı dener; başarısızsa nedeni döner (askıya alma çağırana aittir). entryDate null ise olayın iş günü kullanılır.</summary>
    public async Task<(Journal? Journal, SuspenseReason? Failure)> Attempt(PostingBatch batch, int seq, SourceFact fact, DateOnly? entryDate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(fact);
        var mapping = await mappings.Active(batch.TenantId, fact.Key, ct);
        if (mapping is null)
        {
            return (null, SuspenseReason.Unmapped);
        }

        var split = mapping.Split(fact.Currency, fact.Amount);
        if (split.IsFailure)
        {
            return (null, SuspenseReason.InvalidAmount);
        }

        if (await validator.EnsureActive(batch.TenantId, split.Value.Select(l => l.AccountCode), ct) is not null)
        {
            return (null, SuspenseReason.AccountInvalid);
        }

        var date = entryDate ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(batch.OccurredAt, BusinessCalendar.TimeZone).DateTime);
        var posted = await poster.Post(
            new PostingRequest(
                DeterministicId.For(batch.SourceEventId, seq, "J"), batch.TenantId, date, fact.Description, JournalSource.Auto, fact.Key, batch.SourceEventId, seq,
                split.Value, batch.OccurredAt, batch.Audit),
            ct);
        if (posted.IsSuccess)
        {
            return (posted.Value, null);
        }

        return (null, posted.Error.Code switch
        {
            "Accounting.PeriodClosed" => SuspenseReason.PeriodClosed,
            "Accounting.RateMissing" => SuspenseReason.RateMissing,
            "Accounting.InvalidAmount" => SuspenseReason.InvalidAmount,
            _ => SuspenseReason.AccountInvalid,
        });
    }
}
