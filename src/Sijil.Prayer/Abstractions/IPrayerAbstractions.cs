using Sijil.Core.Results;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;

namespace Sijil.Prayer.Abstractions;

/// <summary>
/// Gives the prayer times of a day.
/// </summary>
public interface IPrayerTimesProvider
{
    SijilResult<PrayerDay> GetTimes(DateOnly date);
}

/// <summary>
/// Decides which reminders a day needs. Pure logic: no I/O, no clock.
/// </summary>
public interface IReminderPlanner
{
    /// <param name="day">The day's prayer times.</param>
    /// <param name="prayed">Prayers already marked; they get no reminders.</param>
    /// <param name="now">Reminders at or before this moment are dropped.</param>
    IReadOnlyList<ScheduledReminder> Plan(PrayerDay day, IReadOnlySet<PrayerName> prayed, DateTimeOffset now);
}

/// <summary>
/// Shows reminders as device notifications. Implemented by the app for each platform.
/// </summary>
public interface IReminderScheduler
{
    /// <summary>Replaces every pending reminder of <paramref name="date"/> with <paramref name="reminders"/>.</summary>
    Task ReplaceAsync(DateOnly date, IReadOnlyList<ScheduledReminder> reminders, CancellationToken cancellationToken = default);

    /// <summary>Cancels the pending reminders of one prayer.</summary>
    Task CancelAsync(DateOnly date, PrayerName prayer, CancellationToken cancellationToken = default);
}

/// <summary>
/// What the screens use: today's prayers, marking, undoing and snoozing.
/// </summary>
public interface IPrayerService
{
    Task<SijilResult<PrayerDayOverview>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a prayer as prayed, now, or at <paramref name="prayedAt"/> when it's marked after the fact
    /// ("I prayed it in its time and forgot to mark it").
    /// </summary>
    Task<SijilResult<PrayerStatus>> MarkAsPrayedAsync(PrayerName prayer, DateOnly? date = null, DateTimeOffset? prayedAt = null, CancellationToken cancellationToken = default);

    Task<SijilResult<PrayerStatus>> UnmarkAsync(PrayerName prayer, DateOnly? date = null, CancellationToken cancellationToken = default);

    Task<SijilResult<ScheduledReminder>> SnoozeAsync(PrayerName prayer, TimeSpan duration, CancellationToken cancellationToken = default);

    /// <summary>Recomputes and schedules the reminders of <paramref name="date"/>. Call on start-up, at midnight and after settings change.</summary>
    Task<SijilResult<IReadOnlyList<ScheduledReminder>>> RefreshRemindersAsync(DateOnly date, CancellationToken cancellationToken = default);
}
