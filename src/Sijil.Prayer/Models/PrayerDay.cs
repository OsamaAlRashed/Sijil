using Sijil.Core.Results;
using Sijil.Prayer.Enums;

namespace Sijil.Prayer.Models;

/// <summary>
/// The prayer times of one day, plus the next day's Fajr (needed to know when Isha's time ends).
/// Create it with <see cref="Create"/>, which guarantees the times are in order.
/// </summary>
public sealed record PrayerDay
{
    private PrayerDay(
        DateOnly date,
        DateTimeOffset fajr,
        DateTimeOffset sunrise,
        DateTimeOffset dhuhr,
        DateTimeOffset asr,
        DateTimeOffset maghrib,
        DateTimeOffset isha,
        DateTimeOffset nextFajr)
    {
        Date = date;
        Fajr = fajr;
        Sunrise = sunrise;
        Dhuhr = dhuhr;
        Asr = asr;
        Maghrib = maghrib;
        Isha = isha;
        NextFajr = nextFajr;
    }

    public DateOnly Date { get; }
    public DateTimeOffset Fajr { get; }
    public DateTimeOffset Sunrise { get; }
    public DateTimeOffset Dhuhr { get; }
    public DateTimeOffset Asr { get; }
    public DateTimeOffset Maghrib { get; }
    public DateTimeOffset Isha { get; }
    public DateTimeOffset NextFajr { get; }

    /// <summary>The middle of the night (between Maghrib and the next Fajr), when Isha's preferred time ends.</summary>
    public DateTimeOffset IslamicMidnight => Maghrib + (NextFajr - Maghrib) / 2;

    public static SijilResult<PrayerDay> Create(
        DateOnly date,
        DateTimeOffset fajr,
        DateTimeOffset sunrise,
        DateTimeOffset dhuhr,
        DateTimeOffset asr,
        DateTimeOffset maghrib,
        DateTimeOffset isha,
        DateTimeOffset nextFajr)
    {
        DateTimeOffset[] ordered = [fajr, sunrise, dhuhr, asr, maghrib, isha, nextFajr];

        for (var i = 1; i < ordered.Length; i++)
        {
            if (ordered[i] <= ordered[i - 1])
                return SijilResult.Failed<PrayerDay>($"Prayer times for {date} are out of order.");
        }

        return new PrayerDay(date, fajr, sunrise, dhuhr, asr, maghrib, isha, nextFajr);
    }

    /// <summary>When the prayer's time starts (the adhan).</summary>
    public DateTimeOffset StartOf(PrayerName prayer) => prayer switch
    {
        PrayerName.Fajr => Fajr,
        PrayerName.Dhuhr => Dhuhr,
        PrayerName.Asr => Asr,
        PrayerName.Maghrib => Maghrib,
        PrayerName.Isha => Isha,
        _ => throw new ArgumentOutOfRangeException(nameof(prayer), prayer, null),
    };

    /// <summary>When the prayer's time ends: sunrise for Fajr, midnight for Isha, the next adhan otherwise.</summary>
    public DateTimeOffset EndOf(PrayerName prayer) => prayer switch
    {
        PrayerName.Fajr => Sunrise,
        PrayerName.Dhuhr => Asr,
        PrayerName.Asr => Maghrib,
        PrayerName.Maghrib => Isha,
        PrayerName.Isha => IslamicMidnight,
        _ => throw new ArgumentOutOfRangeException(nameof(prayer), prayer, null),
    };
}
