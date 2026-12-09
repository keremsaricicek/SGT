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

    /// <summary>İşlemin hedef folio'su: kimlik verilmezse ana folio (gerekirse açılır); verilirse konaklamanın kendi folio'su olmalıdır (Spec 062).</summary>
    public async Task<Result<Folio>> Resolve(TenantId tenantId, Reservation reservation, Guid? folioId, AuditContext audit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        if (folioId is null || folioId == reservation.Id)
        {
            return await GetOrOpen(tenantId, reservation, audit, ct);
        }

        var folio = await folios.Get(tenantId, folioId.Value, ct);
        if (folio is null)
        {
            return HotelErrors.FolioNotFound;
        }

        return folio.ReservationId == reservation.Id ? folio : HotelErrors.ReservationFolioMismatch;
    }

    /// <summary>Ana folio dışındaki (bölünmüş) folioları; çıkışta hepsi kapatılır.</summary>
    public async Task<IReadOnlyList<Folio>> Splits(TenantId tenantId, Guid reservationId, CancellationToken ct) =>
        (await folios.ListByReservation(tenantId, reservationId, ct)).Where(f => f.Id != reservationId).ToList();
}

/// <summary>Oda ücreti gecelerini folioya yazar (Spec 042 KK2). Anahtar (folio, gece) deterministiktir; mevcut gece atlanır.</summary>
public static class NightPoster
{
    public static Guid NightEntryId(Guid reservationId, DateOnly night)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"hotel.night:{reservationId:N}:{night.DayNumber}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    public static Guid ComponentEntryId(Guid reservationId, DateOnly night, int index)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"hotel.package:{reservationId:N}:{night.DayNumber}:{index}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>Girişten upTo gününe (dahil) ve çıkıştan önceki son geceye kadar eksik geceleri yazar; yazılan gece sayısını döner.</summary>
    public static Result<int> Post(Folio folio, Reservation reservation, DateOnly upTo, AuditContext audit, DateTimeOffset at, IReadOnlyList<PackageComponent>? components = null)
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
                NightEntryId(reservation.Id, night), FolioEntryKind.RoomCharge, Money.Of(reservation.RateForNight(night), reservation.Currency), reservation.TaxRatePercent, $"Oda ücreti {night:yyyy-MM-dd}", night, null, null, null, audit, at);
            if (entry.IsFailure)
            {
                return entry.Error;
            }

            // Paket bileşenleri (Spec 073): her gece, oda ücretiyle aynı adımda; anahtar (rezervasyon, gece, sıra) deterministiktir.
            for (var i = 0; components is not null && i < components.Count; i++)
            {
                var c = components[i];
                var component = folio.PostCharge(
                    ComponentEntryId(reservation.Id, night, i), c.Kind, Money.Of(c.AmountPerNight, reservation.Currency), c.TaxRatePercent, $"{c.Description} {night:yyyy-MM-dd}", null, null, null, null, audit, at);
                if (component.IsFailure)
                {
                    return component.Error;
                }
            }

            posted++;
        }

        return posted;
    }
}
