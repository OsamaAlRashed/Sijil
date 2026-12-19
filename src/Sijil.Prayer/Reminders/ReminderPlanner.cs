using Microsoft.Extensions.Options;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;
using Sijil.Prayer.Options;

namespace Sijil.Prayer.Reminders;

/// <summary>
/// The escalation rules, in one place:
/// <list type="number">
/// <item>At the adhan: a quiet notification.</item>
/// <item>After <see cref="PrayerOptions.GentleReminderAfter"/>, if not marked: a silent nudge.</item>
/// <item><see cref="PrayerOptions.FinalReminderBefore"/> before the prayer's time ends: a clearer reminder with sound
/// (and pinned, for <see cref="ReminderStyle.Firm"/>).</item>
/// </list>
/// Reminders too close together are merged, keeping the more insistent one.
/// </summary>
public sealed class ReminderPlanner(IOptionsMonitor<PrayerOptions> options) : IReminderPlanner
{
    /// <inheritdoc/>
    public IReadOnlyList<ScheduledReminder> Plan(PrayerDay day, IReadOnlySet<PrayerName> prayed, DateTimeOffset now)
    {
        var settings = options.CurrentValue;

        return Enum.GetValues<PrayerName>()
            .Where(prayer => !prayed.Contains(prayer))
            .SelectMany(prayer => PlanPrayer(day, prayer, settings))
            .Where(reminder => reminder.At > now)
            .OrderBy(reminder => reminder.At)
            .ToList();
    }

    private static IEnumerable<ScheduledReminder> PlanPrayer(PrayerDay day, PrayerName prayer, PrayerOptions settings)
    {
        var start = day.StartOf(prayer);

        yield return new(day.Date, prayer, ReminderLevel.AtAdhan, start, PlaySound: true, Persistent: false);

        if (settings.ReminderStyle == ReminderStyle.Calm)
            yield break;

        var finalBefore = prayer == PrayerName.Fajr
            ? settings.FajrFinalReminderBeforeSunrise
            : settings.FinalReminderBefore;

        var gentleAt = start + settings.GentleReminderAfter;
        var finalAt = day.EndOf(prayer) - finalBefore;
        var minimumGap = settings.MinimumGapBetweenReminders;

        if (finalAt - gentleAt >= minimumGap)
            yield return new(day.Date, prayer, ReminderLevel.Gentle, gentleAt, PlaySound: false, Persistent: false);

        if (finalAt - start >= minimumGap)
            yield return new(day.Date, prayer, ReminderLevel.Final, finalAt, PlaySound: true,
                Persistent: settings.ReminderStyle == ReminderStyle.Firm);
    }
}
