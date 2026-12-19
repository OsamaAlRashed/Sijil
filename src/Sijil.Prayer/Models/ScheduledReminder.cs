using Sijil.Prayer.Enums;

namespace Sijil.Prayer.Models;

/// <summary>
/// A notification to show at <see cref="At"/> unless the prayer is marked before then.
/// </summary>
public sealed record ScheduledReminder(
    DateOnly Date,
    PrayerName Prayer,
    ReminderLevel Level,
    DateTimeOffset At,
    bool PlaySound,
    bool Persistent)
{
    /// <summary>
    /// A stable numeric id, so the platform can replace or cancel this exact notification.
    /// Same date, prayer and level always give the same id.
    /// </summary>
    public int NotificationId
        => (Date.DayNumber % 100_000) * 100 + (int)Prayer * 10 + (int)Level;
}
