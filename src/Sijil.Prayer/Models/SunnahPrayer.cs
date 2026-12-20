using Sijil.Prayer.Enums;

namespace Sijil.Prayer.Models;

/// <summary>The confirmed sunnah prayers (السنن الرواتب) and the witr.</summary>
public enum SunnahPrayer
{
    FajrBefore,
    DhuhrBefore,
    DhuhrAfter,
    MaghribAfter,
    IshaAfter,
    Witr,
}

public static class SunnahPrayers
{
    public static IReadOnlyList<SunnahPrayer> All { get; } = Enum.GetValues<SunnahPrayer>();

    /// <summary>The fard prayer each one goes with (the witr goes with Isha).</summary>
    public static PrayerName With(this SunnahPrayer sunnah) => sunnah switch
    {
        SunnahPrayer.FajrBefore => PrayerName.Fajr,
        SunnahPrayer.DhuhrBefore or SunnahPrayer.DhuhrAfter => PrayerName.Dhuhr,
        SunnahPrayer.MaghribAfter => PrayerName.Maghrib,
        _ => PrayerName.Isha,
    };

    public static IEnumerable<SunnahPrayer> For(PrayerName prayer) => All.Where(s => s.With() == prayer);

    public static int Rakahs(this SunnahPrayer sunnah) => sunnah switch
    {
        SunnahPrayer.DhuhrBefore => 4,
        SunnahPrayer.Witr => 1,
        _ => 2,
    };

    public static string ToArabic(this SunnahPrayer sunnah) => sunnah switch
    {
        SunnahPrayer.FajrBefore => "سنة الفجر",
        SunnahPrayer.DhuhrBefore => "قبل الظهر",
        SunnahPrayer.DhuhrAfter => "بعد الظهر",
        SunnahPrayer.MaghribAfter => "سنة المغرب",
        SunnahPrayer.IshaAfter => "سنة العشاء",
        _ => "الوتر",
    };
}

/// <summary>How the sunnah prayers went over a stretch of days.</summary>
public sealed record SunnahStats(int Days, IReadOnlyDictionary<SunnahPrayer, int> Prayed)
{
    public int Total => Prayed.Values.Sum();

    public int Possible => Days * SunnahPrayers.All.Count;

    public int Percent => Possible == 0 ? 0 : Total * 100 / Possible;

    public int this[SunnahPrayer sunnah] => Prayed.GetValueOrDefault(sunnah);
}
