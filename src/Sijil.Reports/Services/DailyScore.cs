using Sijil.Prayer.Models;
using Sijil.Quran.Models;

namespace Sijil.Reports.Services;

/// <summary>
/// The day's score out of 100: prayers weigh 70 (on time 14 each, late in its time 9, after its time 4), the wird 30 (in proportion to the plan).
/// Kept simple and explainable on purpose: the user should understand why a day got its number.
/// </summary>
public static class DailyScore
{
    public const int OnTimePrayer = 14;
    public const int LatePrayer = 9;
    public const int OutOfTimePrayer = 4;
    public const int WirdWeight = 30;

    public static int Compute(PrayerDayOverview prayers, TimeSpan lateAfter, WirdProgress wird)
    {
        var prayerPoints = prayers.Prayers
            .Where(p => p.IsPrayed)
            .Sum(p => p.IsOutOfTime ? OutOfTimePrayer : p.IsLate(lateAfter) ? LatePrayer : OnTimePrayer);

        var wirdRatio = Math.Min(1.0, wird.PagesReadToday / (double)wird.Plan.PagesPerDay);

        return prayerPoints + (int)Math.Round(WirdWeight * wirdRatio);
    }
}
