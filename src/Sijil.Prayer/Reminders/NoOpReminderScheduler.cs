using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;

namespace Sijil.Prayer.Reminders;

/// <summary>
/// Used where the platform shows no notifications (tests, previews). The app replaces it.
/// </summary>
internal sealed class NoOpReminderScheduler : IReminderScheduler
{
    public Task ReplaceAsync(DateOnly date, IReadOnlyList<ScheduledReminder> reminders, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task CancelAsync(DateOnly date, PrayerName prayer, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
