using Sijil.Prayer.Enums;

namespace Sijil.Prayer.Models;

/// <summary>
/// One prayer of the day and whether (and when) it was marked as prayed.
/// </summary>
public sealed record PrayerStatus(PrayerName Prayer, DateTimeOffset Adhan, DateTimeOffset? PrayedAt)
{
    public bool IsPrayed => PrayedAt is not null;

    /// <summary>How long after the adhan it was prayed.</summary>
    public TimeSpan? Delay => PrayedAt - Adhan;

    public bool IsLate(TimeSpan threshold) => Delay > threshold;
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
