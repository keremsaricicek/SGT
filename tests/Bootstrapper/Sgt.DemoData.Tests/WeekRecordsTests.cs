using Sgt.DemoData;
using Sgt.DemoData.Steps;

namespace Sgt.DemoData.Tests;

public sealed class WeekRecordsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Showcase_olcegi_yedi_gunun_tamamini_kapsar()
    {
        var window = WeekRecords.Window(DemoTimeline.Ending(Now, DemoScale.Showcase));

        Assert.Equal(7, window.Count);
        Assert.Equal(new DateOnly(2026, 11, 29), window[0]);
        Assert.Equal(new DateOnly(2026, 12, 5), window[^1]);
    }

    [Fact]
    public void Uzun_donemde_yalniz_son_yedi_gun_yazilir()
    {
        var window = WeekRecords.Window(DemoTimeline.Ending(Now, DemoScale.Full));

        Assert.Equal(WeekRecords.WindowDays, window.Count);
        Assert.Equal(new DateOnly(2026, 11, 29), window[0]);
        Assert.DoesNotContain(new DateOnly(2026, 11, 28), window);
    }

    [Fact]
    public void Kisa_olcekte_simule_edilen_gunlerin_tamami_yazilir()
    {
        var window = WeekRecords.Window(DemoTimeline.Ending(Now, DemoScale.Small));

        Assert.Equal(DemoScale.Small.Days, window.Count);
        Assert.Equal(DemoTimeline.Ending(Now, DemoScale.Small).PastDays, window);
    }

    [Fact]
    public void Bugun_pencereye_girmez()
    {
        var timeline = DemoTimeline.Ending(Now, DemoScale.Showcase);

        Assert.DoesNotContain(timeline.Today, WeekRecords.Window(timeline));
    }

    [Fact]
    public void Vardiya_duzeni_her_gun_personelin_cogunu_calistirir()
    {
        for (var day = 0; day < 7; day++)
        {
            var working = Enumerable.Range(0, 8).Count(i => WeekRecords.Works(day, i));

            Assert.True(working >= 5, $"Gün {day}: yalnız {working} vardiya.");
        }
    }
}
