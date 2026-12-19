using Sijil.Prayer.Enums;

namespace Sijil.Prayer.Models;

/// <summary>
/// Arabic names of the prayers.
/// </summary>
public static class PrayerNames
{
    public static string ToArabic(this PrayerName prayer) => prayer switch
    {
        PrayerName.Fajr => "الفجر",
        PrayerName.Dhuhr => "الظهر",
        PrayerName.Asr => "العصر",
        PrayerName.Maghrib => "المغرب",
        PrayerName.Isha => "العشاء",
        _ => prayer.ToString(),
    };
}
