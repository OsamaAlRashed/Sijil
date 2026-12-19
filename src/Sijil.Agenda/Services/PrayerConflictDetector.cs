using Sijil.Agenda.Models;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;

namespace Sijil.Agenda.Services;

/// <summary>
/// Finds prayers whose adhan falls inside a time range, and suggests a start after the prayer.
/// </summary>
public static class PrayerConflictDetector
{
    /// <summary>Time given to pray before the suggested start.</summary>
    public static readonly TimeSpan TimeToPray = TimeSpan.FromMinutes(20);

    /// <summary>Suggested starts are rounded up to this step, so they look like times people pick.</summary>
    public static readonly TimeSpan RoundingStep = TimeSpan.FromMinutes(15);

    public static IReadOnlyList<PrayerConflict> Find(DateTimeOffset start, DateTimeOffset end, PrayerDay day)
        => Enum.GetValues<PrayerName>()
            .Select(prayer => (Prayer: prayer, Adhan: day.StartOf(prayer)))
            .Where(p => p.Adhan >= start && p.Adhan < end)
            .Select(p => new PrayerConflict(p.Prayer, p.Adhan, RoundUp(p.Adhan + TimeToPray, RoundingStep)))
            .ToList();

    public static DateTimeOffset RoundUp(DateTimeOffset time, TimeSpan step)
    {
        var remainder = time.Ticks % step.Ticks;
        return remainder == 0 ? time : time.AddTicks(step.Ticks - remainder);
    }
}
