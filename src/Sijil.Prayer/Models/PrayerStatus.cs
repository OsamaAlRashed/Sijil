using Sijil.Prayer.Enums;

namespace Sijil.Prayer.Models;

/// <summary>
/// One prayer of the day and whether (and when) it was marked as prayed.
/// </summary>
public sealed record PrayerStatus(PrayerName Prayer, DateTimeOffset Adhan, DateTimeOffset? PrayedAt)
{
    /// <summary>When its time runs out: sunrise for Fajr, Asr for Dhuhr, Maghrib for Asr, Isha for Maghrib, midnight for Isha.</summary>
    public DateTimeOffset? End { get; init; }

    public bool IsPrayed => PrayedAt is not null;

    /// <summary>Prayed after its time had run out (قضاء): Fajr after sunrise, Isha after midnight, and so on.</summary>
    public bool IsOutOfTime => PrayedAt is { } at && End is { } end && at >= end;

    /// <summary>Not prayed, and its time has run out.</summary>
    public bool IsMissed(DateTimeOffset now) => !IsPrayed && End is { } end && now >= end;

    /// <summary>
    /// The middle of its time (from the adhan to when its time runs out). Prayed before it counts as early in its time
    /// (أول الوقت), after it as late (متأخرة), even though it's still in its time.
    /// </summary>
    public DateTimeOffset? Midpoint => End is { } end ? Adhan + ((end - Adhan) / 2) : null;

    /// <summary>On time, late in its time, or after it, for the screens and reports.</summary>
    public PrayerTiming Timing(TimeSpan lateAfter, DateTimeOffset now)
        => PrayedAt is null ? (IsMissed(now) ? PrayerTiming.Missed : PrayerTiming.NotYet)
           : IsOutOfTime ? PrayerTiming.OutOfTime
           : IsLate(lateAfter) ? PrayerTiming.InTime
           : PrayerTiming.Early;

    /// <summary>How long after the adhan it was prayed.</summary>
    public TimeSpan? Delay => PrayedAt - Adhan;

    /// <summary>
    /// Prayed in the second half of its time (or after it). <paramref name="fallback"/> is used only when the end of its
    /// time isn't known.
    /// </summary>
    public bool IsLate(TimeSpan fallback)
        => PrayedAt is { } at && (Midpoint is { } middle ? at >= middle : at - Adhan > fallback);
}

/// <summary>
/// The prayer times of a day together with what was prayed.
/// </summary>
public sealed record PrayerDayOverview(PrayerDay Times, IReadOnlyList<PrayerStatus> Prayers)
{
    public int PrayedCount => Prayers.Count(p => p.IsPrayed);

    public PrayerStatus this[PrayerName prayer] => Prayers.Single(p => p.Prayer == prayer);

    /// <summary>The prayer whose time we're in at <paramref name="now"/>, or null before Fajr and between sunrise and Dhuhr.</summary>
    public PrayerStatus? Current(DateTimeOffset now)
        => Prayers.LastOrDefault(p => p.Adhan <= now && now < Times.EndOf(p.Prayer));

    /// <summary>The next prayer that hasn't started yet.</summary>
    public PrayerStatus? Next(DateTimeOffset now)
        => Prayers.FirstOrDefault(p => p.Adhan > now);
}

/// <summary>When a prayer was prayed, relative to its time.</summary>
public enum PrayerTiming
{
    /// <summary>Its time hasn't run out and it isn't prayed yet.</summary>
    NotYet,

    /// <summary>In the first half of its time.</summary>
    Early,

    /// <summary>In the second half of its time: late, but still in its time.</summary>
    InTime,

    /// <summary>After its time ran out (قضاء).</summary>
    OutOfTime,

    /// <summary>Its time ran out and it isn't marked.</summary>
    Missed,
}
