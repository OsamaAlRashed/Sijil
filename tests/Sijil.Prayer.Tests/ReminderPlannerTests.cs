using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;
using Sijil.Prayer.Options;
using Sijil.Prayer.Reminders;
using Sijil.Tests.Shared;

namespace Sijil.Prayer.Tests;

public class ReminderPlannerTests
{
    private static readonly DateOnly Date = new(2026, 12, 19);
    private static readonly PrayerDay Day = FakePrayerTimesProvider.Day(Date);
    private static readonly DateTimeOffset BeforeFajr = FakeDateTimeProvider.At(2026, 12, 19, 4, 0);

    private static ReminderPlanner CreateSut(Action<PrayerOptions>? configure = null)
    {
        var options = new PrayerOptions();
        configure?.Invoke(options);
        return new ReminderPlanner(new StaticOptionsMonitor<PrayerOptions>(options));
    }

    private static TimeOnly Time(ScheduledReminder reminder) => TimeOnly.FromTimeSpan(reminder.At.TimeOfDay);

    [Fact]
    public void Plan_ShouldEscalateInThreeSteps_WhenStyleIsBalanced()
    {
        // Act
        var asr = CreateSut().Plan(Day, new HashSet<PrayerName>(), BeforeFajr)
            .Where(r => r.Prayer == PrayerName.Asr)
            .ToList();

        // Assert: adhan 15:20, +25 min, then 40 min before Maghrib (17:39).
        Assert.Equal([ReminderLevel.AtAdhan, ReminderLevel.Gentle, ReminderLevel.Final], asr.Select(r => r.Level));
        Assert.Equal([new TimeOnly(15, 20), new TimeOnly(15, 45), new TimeOnly(16, 59)], asr.Select(Time));
        Assert.False(asr[1].PlaySound);
        Assert.True(asr[2].PlaySound);
        Assert.False(asr[2].Persistent);
    }

    [Fact]
    public void Plan_ShouldOnlyNotifyAtAdhan_WhenStyleIsCalm()
    {
        var reminders = CreateSut(o => o.ReminderStyle = ReminderStyle.Calm)
            .Plan(Day, new HashSet<PrayerName>(), BeforeFajr);

        Assert.Equal(5, reminders.Count);
        Assert.All(reminders, r => Assert.Equal(ReminderLevel.AtAdhan, r.Level));
    }

    [Fact]
    public void Plan_ShouldPinTheFinalReminder_WhenStyleIsFirm()
    {
        var finals = CreateSut(o => o.ReminderStyle = ReminderStyle.Firm)
            .Plan(Day, new HashSet<PrayerName>(), BeforeFajr)
            .Where(r => r.Level == ReminderLevel.Final);

        Assert.All(finals, r => Assert.True(r.Persistent));
    }

    [Fact]
    public void Plan_ShouldSkipPrayedPrayers()
    {
        var reminders = CreateSut().Plan(Day, new HashSet<PrayerName> { PrayerName.Fajr, PrayerName.Dhuhr }, BeforeFajr);

        Assert.DoesNotContain(reminders, r => r.Prayer is PrayerName.Fajr or PrayerName.Dhuhr);
    }

    [Fact]
    public void Plan_ShouldDropRemindersInThePast()
    {
        // Arrange: 15:50 is after Asr's adhan and gentle nudge.
        var now = FakeDateTimeProvider.At(2026, 12, 19, 15, 50);

        // Act
        var asr = CreateSut().Plan(Day, new HashSet<PrayerName>(), now).Where(r => r.Prayer == PrayerName.Asr);

        // Assert
        Assert.Equal(ReminderLevel.Final, Assert.Single(asr).Level);
    }

    [Fact]
    public void Plan_ShouldEndFajrBeforeSunrise()
    {
        var final = CreateSut().Plan(Day, new HashSet<PrayerName>(), BeforeFajr)
            .Single(r => r is { Prayer: PrayerName.Fajr, Level: ReminderLevel.Final });

        // Sunrise 06:56 − 30 min.
        Assert.Equal(new TimeOnly(6, 26), Time(final));
    }

    [Fact]
    public void Plan_ShouldMergeTheGentleNudge_WhenItWouldCrowdTheFinalReminder()
    {
        // Maghrib 17:39 → Isha 18:58. Gentle at 18:04; a final 50 min before Isha (18:08) is only 4 min later.
        var maghrib = CreateSut(o => o.FinalReminderBefore = TimeSpan.FromMinutes(50))
            .Plan(Day, new HashSet<PrayerName>(), BeforeFajr)
            .Where(r => r.Prayer == PrayerName.Maghrib);

        Assert.Equal([ReminderLevel.AtAdhan, ReminderLevel.Final], maghrib.Select(r => r.Level));
    }

    [Fact]
    public void NotificationId_ShouldBeStableAndDistinct()
    {
        var reminders = CreateSut().Plan(Day, new HashSet<PrayerName>(), BeforeFajr);

        Assert.Equal(reminders.Count, reminders.Select(r => r.NotificationId).Distinct().Count());
    }
}
