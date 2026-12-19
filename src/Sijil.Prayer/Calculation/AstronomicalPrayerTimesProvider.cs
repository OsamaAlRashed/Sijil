using Microsoft.Extensions.Options;
using Sijil.Core.Abstractions;
using Sijil.Core.Results;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;
using Sijil.Prayer.Options;

namespace Sijil.Prayer.Calculation;

/// <summary>
/// Computes prayer times offline from the sun's position, so the app needs no internet for them.
/// </summary>
/// <remarks>
/// Based on the well-known PrayTimes algorithm (Hamid Zarrabi-Zadeh), with one refinement pass.
/// Results are rounded to the nearest minute, like published timetables.
/// </remarks>
public sealed class AstronomicalPrayerTimesProvider(
    IOptionsMonitor<PrayerOptions> options,
    IDateTimeProvider dateTimeProvider) : IPrayerTimesProvider
{
    /// <inheritdoc/>
    public SijilResult<PrayerDay> GetTimes(DateOnly date)
    {
        var settings = options.CurrentValue;

        if (!settings.Location.IsValid)
            return SijilResult.Failed<PrayerDay>("الموقع المحفوظ مو صحيح.");

        var today = Compute(date, settings, dateTimeProvider.TimeZone);
        var tomorrow = Compute(date.AddDays(1), settings, dateTimeProvider.TimeZone);

        if (today is null || tomorrow is null)
            return SijilResult.Failed<PrayerDay>("ما قدرت احسب أوقات الصلاة لهالموقع بهاليوم.");

        var t = today.Value;

        return PrayerDay.Create(date, t.Fajr, t.Sunrise, t.Dhuhr, t.Asr, t.Maghrib, t.Isha, tomorrow.Value.Fajr);
    }

    private static RawTimes? Compute(DateOnly date, PrayerOptions settings, TimeZoneInfo timeZone)
    {
        var method = MethodParameters.For(settings.Method);
        var midnight = date.ToDateTime(TimeOnly.MinValue);
        var offset = timeZone.GetUtcOffset(midnight.AddHours(12));
        var solar = new SolarCalculator(date, settings.Location);

        var fajr = solar.SunAngleTime(method.FajrAngle, 5 / 24.0, beforeNoon: true);
        var sunrise = solar.SunAngleTime(SolarCalculator.RiseSetAngle, 6 / 24.0, beforeNoon: true);
        var dhuhr = solar.MidDay(12 / 24.0);
        var asr = solar.AsrTime(settings.Asr == AsrMethod.Hanafi ? 2 : 1, 13 / 24.0);
        var maghrib = solar.SunAngleTime(SolarCalculator.RiseSetAngle, 18 / 24.0, beforeNoon: false);
        var isha = method.IshaMinutesAfterMaghrib is { } minutes
            ? maghrib + minutes / 60.0
            : solar.SunAngleTime(method.IshaAngle, 18 / 24.0, beforeNoon: false);

        double[] hours = [fajr, sunrise, dhuhr, asr, maghrib, isha];

        if (hours.Any(double.IsNaN))
            return null;

        // Solar time → local clock time.
        var shift = offset.TotalHours - settings.Location.Longitude / 15;

        DateTimeOffset ToClock(double h, int adjustMinutes)
        {
            var minutes = Math.Round((h + shift) * 60) + adjustMinutes;
            return new DateTimeOffset(midnight, offset).AddMinutes(minutes);
        }

        int User(PrayerName prayer) => settings.MinuteAdjustments.GetValueOrDefault(prayer);

        return new RawTimes(
            ToClock(fajr, method.Adjust.Fajr + User(PrayerName.Fajr)),
            ToClock(sunrise, method.Adjust.Sunrise),
            ToClock(dhuhr, method.Adjust.Dhuhr + User(PrayerName.Dhuhr)),
            ToClock(asr, method.Adjust.Asr + User(PrayerName.Asr)),
            ToClock(maghrib, method.Adjust.Maghrib + User(PrayerName.Maghrib)),
            ToClock(isha, method.Adjust.Isha + User(PrayerName.Isha)));
    }

    private readonly record struct RawTimes(
        DateTimeOffset Fajr,
        DateTimeOffset Sunrise,
        DateTimeOffset Dhuhr,
        DateTimeOffset Asr,
        DateTimeOffset Maghrib,
        DateTimeOffset Isha);
}
