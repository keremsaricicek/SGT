using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Folios;

/// <summary>Çevrim sonucu: folio tutarı; yabancı paraysa özgün tutar ve çapraz kur.</summary>
public sealed record Conversion(Money Folio, Money? Original, decimal? Rate);

/// <summary>
/// Para birimi çevrimi (Spec 042 KK3): TRY karşılığı = tutar × Alış kuru(kaynak birim); folio tutarı = TRY karşılığı ÷ Satış kuru(folio birimi),
/// 2 ondalık, AwayFromZero. Kur Configuration'dan okunur (istemciden değil).
/// </summary>
public sealed class CurrencyConverter(IExchangeRateQuery rates, IClock clock)
{
    public async Task<Result<Conversion>> ToFolio(TenantId tenantId, Money source, string folioCurrency, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (string.Equals(source.Currency, folioCurrency, StringComparison.Ordinal))
        {
            return new Conversion(source, null, null);
        }

        var now = clock.UtcNow;
        var buy = 1m;
        if (source.Currency != SupportedCurrencies.Base)
        {
            var r = await rates.RateAt(tenantId, source.Currency, now, ct);
            if (r is null || r.Buy <= 0)
            {
                return HotelErrors.ExchangeRateMissing;
            }

            buy = r.Buy;
        }

        var sell = 1m;
        if (folioCurrency != SupportedCurrencies.Base)
        {
            var r = await rates.RateAt(tenantId, folioCurrency, now, ct);
            if (r is null || r.Sell <= 0)
            {
                return HotelErrors.ExchangeRateMissing;
            }

            sell = r.Sell;
        }

        var amount = decimal.Round(source.Amount * buy / sell, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            return HotelErrors.InvalidAmount;
        }

        return new Conversion(Money.Of(amount, folioCurrency), source, decimal.Round(buy / sell, 8, MidpointRounding.AwayFromZero));
    }
}

/// <summary>Folio'yu (rezervasyon kimliğiyle) okur; yoksa açar.</summary>
public sealed class FolioAccess(IFolioRepository folios, IClock clock)
{
    public async Task<Folio> GetOrOpen(TenantId tenantId, Reservation reservation, AuditContext audit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        if (await folios.Get(tenantId, reservation.Id, ct) is { } existing)
        {
            return existing;
        }

        var folio = Folio.Open(reservation.Id, tenantId, reservation.Currency, audit, clock.UtcNow);
        folios.Add(folio);
        return folio;
    }
}

/// <summary>Oda ücreti gecelerini folioya yazar (Spec 042 KK2). Anahtar (folio, gece) deterministiktir; mevcut gece atlanır.</summary>
public static class NightPoster
{
    public static Guid NightEntryId(Guid reservationId, DateOnly night)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"hotel.night:{reservationId:N}:{night.DayNumber}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>Girişten upTo gününe (dahil) ve çıkıştan önceki son geceye kadar eksik geceleri yazar; yazılan gece sayısını döner.</summary>
    public static Result<int> Post(Folio folio, Reservation reservation, DateOnly upTo, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(folio);
        ArgumentNullException.ThrowIfNull(reservation);
        var last = Math.Min(upTo.DayNumber, reservation.Departure.DayNumber - 1);
        var posted = 0;
        for (var day = reservation.Arrival.DayNumber; day <= last; day++)
        {
            var night = DateOnly.FromDayNumber(day);
            if (folio.HasNight(night))
            {
                continue;
            }

            var entry = folio.PostCharge(
                NightEntryId(reservation.Id, night), FolioEntryKind.RoomCharge, reservation.NightlyRate, reservation.TaxRatePercent, $"Oda ücreti {night:yyyy-MM-dd}", night, null, null, null, audit, at);
            if (entry.IsFailure)
            {
                return entry.Error;
            }

            posted++;
        }

        return posted;
    }
}
