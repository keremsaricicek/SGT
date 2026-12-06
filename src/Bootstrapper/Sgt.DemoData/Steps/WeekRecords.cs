using Sgt.Modules.Hotel.Application.Operations;

namespace Sgt.DemoData.Steps;

/// <summary>
/// Son yedi günün F&amp;B adisyonları, oda temizliği ve personel vardiyaları (Spec 056). Her kayıt gerçek handler'dan geçer ve
/// o günün saatinde yazılır (saat yalnız ileri gider, bkz. <see cref="DayPlan"/>). Rastgelelik kullanılmaz: düzen gün ve personel
/// sırasından türer, aynı tohum aynı veriyi üretir.
/// </summary>
public sealed class WeekRecords(FoodBeverageDesk fb, HotelDesk hotel, StaffDesk staff, DemoOutbox outbox)
{
    /// <summary>Kayıtların yazıldığı gün sayısı (bugünden geriye).</summary>
    public const int WindowDays = 7;

    /// <summary>Kayıt yazılacak günler, eskiden yeniye (bugün hariç).</summary>
    public static IReadOnlyList<DateOnly> Window(DemoTimeline timeline)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        return timeline.PastDays.TakeLast(WindowDays).ToList();
    }

    /// <summary>Personel sırasına göre vardiya düzeni: her gün personelin dörtte üçü çalışır.</summary>
    public static bool Works(int dayIndex, int staffIndex) => (dayIndex + staffIndex) % 4 != 0;

    /// <summary>Verilen günün kayıtlarını gün planına ekler.</summary>
    public void Plan(DemoRun run, DateOnly day, int dayIndex, DayPlan plan)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(plan);

        DateTimeOffset At(int hour, int minute) => DemoTimeline.At(day, new TimeOnly(hour, minute));

        // F&B: bar öğle sonrası, restoran akşam; iki farklı oyuncu.
        var guests = run.Players.Where(p => !p.IsRestricted).ToList();
        var barGuest = guests[(dayIndex * 2) % guests.Count];
        var restaurantGuest = guests[((dayIndex * 2) + 1) % guests.Count];
        // Nakit adisyon kasa vardiyasına işlenir (olay); boşaltma satışla aynı anda biter, vardiya yarış etmez.
        plan.At(At(19, 0), async ct => { await fb.Sell(run, "Bar 1", barGuest.Id, "Cash", null, false, ct); await outbox.DrainAll(ct); });
        plan.At(At(21, 30), async ct => { await fb.Sell(run, "Masa 4", restaurantGuest.Id, "Cash", null, true, ct); await outbox.DrainAll(ct); });

        // Otel: bir oda her gün başlat / bitir / denetle (farklı kullanıcılar).
        var rooms = HotelDesk.HousekeepingRoomIndexes;
        var room = run.Rooms[rooms[dayIndex % rooms.Length]];
        plan.At(At(10, 30), ct => hotel.Clean(run, room, HousekeepingAction.Start, DemoUsers.Cashier, ct));
        plan.At(At(11, 15), ct => hotel.Clean(run, room, HousekeepingAction.Finish, DemoUsers.Cashier, ct));
        plan.At(At(12, 0), ct => hotel.Clean(run, room, HousekeepingAction.Inspect, DemoUsers.CasinoManager, ct));

        // İK: çalışan personelin 08:00–16:00 vardiyası.
        for (var i = 0; i < run.Staff.Count; i++)
        {
            if (!Works(dayIndex, i))
            {
                continue;
            }

            var person = run.Staff[i];
            var start = At(8, 0);
            var end = At(16, 0);
            plan.At(start, ct => staff.PlanShift(run, person, start, end, ct));
        }
    }
}
