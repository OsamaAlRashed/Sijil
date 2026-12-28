using Microsoft.Extensions.DependencyInjection;
using Sijil.Core.Abstractions;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.DependencyInjection;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Events;
using Sijil.Prayer.Models;
using Sijil.Tests.Shared;

namespace Sijil.Prayer.Tests;

public class PrayerServiceTests
{
    private static readonly DateOnly Date = new(2026, 12, 19);

    private readonly FakeReminderScheduler _scheduler = new();

    private (IPrayerService Sut, IEventStore Store, FakeDateTimeProvider Clock) Create(int hour, int minute)
    {
        var (services, clock) = TestHost.Create(FakeDateTimeProvider.At(2026, 12, 19, hour, minute), s =>
        {
            s.AddSingleton<IPrayerTimesProvider, FakePrayerTimesProvider>();
            s.AddSingleton<IReminderScheduler>(_scheduler);
            s.AddSijilPrayer();
        });

        return (services.GetRequiredService<IPrayerService>(), services.GetRequiredService<IEventStore>(), clock);
    }

    [Fact]
    public async Task MarkAsPrayedAsync_ShouldFail_WhenThePrayerTimeHasNotStarted()
    {
        var (sut, _, _) = Create(15, 0);

        var result = await sut.MarkAsPrayedAsync(PrayerName.Asr);

        Assert.True(result.IsFailed);
    }

    [Fact]
    public async Task MarkAsPrayedAsync_ShouldRecordAndCancelReminders()
    {
        // Arrange
        var (sut, _, _) = Create(15, 41);

        // Act
        var result = await sut.MarkAsPrayedAsync(PrayerName.Asr);
        var day = await sut.GetDayAsync(Date);

        // Assert
        Assert.True(result.IsSucceeded);
        Assert.Equal(TimeSpan.FromMinutes(21), result.Value.Delay);
        Assert.True(day.Value!.Prayers.Single(p => p.Prayer == PrayerName.Asr).IsPrayed);
        Assert.Contains((Date, PrayerName.Asr), _scheduler.Cancelled);
    }

    [Fact]
    public async Task MarkAsPrayedAsync_ShouldBeIdempotent()
    {
        var (sut, store, _) = Create(15, 41);

        await sut.MarkAsPrayedAsync(PrayerName.Asr);
        await sut.MarkAsPrayedAsync(PrayerName.Asr);

        Assert.Single(await store.ReadAsync<PrayerMarked>());
    }

    [Fact]
    public async Task UnmarkAsync_ShouldBringRemindersBack()
    {
        // Arrange
        var (sut, _, clock) = Create(15, 30);
        await sut.MarkAsPrayedAsync(PrayerName.Asr);
        clock.Advance(TimeSpan.FromMinutes(1));

        // Act
        await sut.UnmarkAsync(PrayerName.Asr);
        var day = await sut.GetDayAsync(Date);

        // Assert
        Assert.False(day.Value!.Prayers.Single(p => p.Prayer == PrayerName.Asr).IsPrayed);
        Assert.Contains(_scheduler.Pending, r => r is { Prayer: PrayerName.Asr, Level: ReminderLevel.Gentle });
    }

    [Fact]
    public async Task SnoozeAsync_ShouldScheduleASnoozedReminder()
    {
        var (sut, _, _) = Create(15, 30);

        var snoozed = await sut.SnoozeAsync(PrayerName.Asr, TimeSpan.FromMinutes(10));

        Assert.True(snoozed.IsSucceeded);
        Assert.Contains(_scheduler.Pending, r => r.Level == ReminderLevel.Snoozed && r.At == snoozed.Value.At);
    }

    [Fact]
    public async Task MarkAsPrayedAsync_ShouldCountForYesterday_WhenIshaIsMarkedAfterMidnight()
    {
        // Arrange: 00:20 on the 20th, marking the 19th's Isha.
        var (sut, _, clock) = Create(23, 0);
        clock.Now = FakeDateTimeProvider.At(2026, 12, 20, 0, 20);

        // Act
        await sut.MarkAsPrayedAsync(PrayerName.Isha, Date);
        var day = await sut.GetDayAsync(Date);

        // Assert
        Assert.True(day.Value!.Prayers.Single(p => p.Prayer == PrayerName.Isha).IsPrayed);
    }
}

public class PrayerTimingTests
{
    private static readonly DateOnly Date = new(2026, 12, 19);

    private static (IPrayerService Prayers, ISunnahService Sunnah) Create(int hour, int minute)
    {
        var (services, _) = TestHost.Create(FakeDateTimeProvider.At(2026, 12, 19, hour, minute), s =>
        {
            s.AddSingleton<IPrayerTimesProvider, FakePrayerTimesProvider>();
            s.AddSijilPrayer();
        });

        return (services.GetRequiredService<IPrayerService>(), services.GetRequiredService<ISunnahService>());
    }

    [Fact]
    public async Task MarkAsPrayedAsync_Should_BeOutOfTime_When_FajrIsMarkedAfterSunrise()
    {
        // Arrange: Fajr 05:36, sunrise 06:56
        var (sut, _) = Create(7, 30);

        // Act
        var status = await sut.MarkAsPrayedAsync(PrayerName.Fajr);

        // Assert
        Assert.True(status.Value!.IsOutOfTime);
        Assert.Equal(PrayerTiming.OutOfTime, status.Value.Timing(TimeSpan.FromMinutes(30), FakeDateTimeProvider.At(2026, 12, 19, 7, 30)));
    }

    [Fact]
    public async Task MarkAsPrayedAsync_Should_KeepItInTime_When_TheUserSaysItWasPrayedInItsTime()
    {
        var (sut, _) = Create(7, 30);

        await sut.MarkAsPrayedAsync(PrayerName.Fajr, Date, FakeDateTimeProvider.At(2026, 12, 19, 6, 0));
        var day = await sut.GetDayAsync(Date);

        Assert.False(day.Value![PrayerName.Fajr].IsOutOfTime);
        Assert.Equal(PrayerTiming.Early, day.Value[PrayerName.Fajr].Timing(TimeSpan.FromMinutes(20), FakeDateTimeProvider.At(2026, 12, 19, 7, 30)));
    }

    [Theory]
    [InlineData(6, 10, PrayerTiming.Early)]   // Fajr 05:36 → sunrise 06:56: middle 06:16
    [InlineData(6, 20, PrayerTiming.InTime)]
    [InlineData(6, 55, PrayerTiming.InTime)]
    [InlineData(7, 0, PrayerTiming.OutOfTime)]
    public async Task Timing_Should_SplitThePrayersTimeInHalf(int hour, int minute, PrayerTiming expected)
    {
        // Arrange
        var (sut, _) = Create(7, 30);
        var at = FakeDateTimeProvider.At(2026, 12, 19, hour, minute);

        // Act
        await sut.MarkAsPrayedAsync(PrayerName.Fajr, Date, at);
        var fajr = (await sut.GetDayAsync(Date)).Value![PrayerName.Fajr];

        // Assert
        Assert.Equal(expected, fajr.Timing(TimeSpan.FromMinutes(20), FakeDateTimeProvider.At(2026, 12, 19, 7, 30)));
    }

    [Fact]
    public async Task GetDayAsync_Should_ShowAPrayerAsMissed_When_ItsTimeRanOutUnmarked()
    {
        var (sut, _) = Create(7, 30);

        var day = await sut.GetDayAsync(Date);

        Assert.True(day.Value![PrayerName.Fajr].IsMissed(FakeDateTimeProvider.At(2026, 12, 19, 7, 30)));
        Assert.False(day.Value[PrayerName.Dhuhr].IsMissed(FakeDateTimeProvider.At(2026, 12, 19, 7, 30)));
    }

    [Fact]
    public async Task SunnahToggleAsync_Should_TickUntick_And_Count()
    {
        // Arrange
        var (_, sut) = Create(22, 0);

        // Act
        await sut.ToggleAsync(Date, SunnahPrayer.FajrBefore);
        await sut.ToggleAsync(Date, SunnahPrayer.Witr);
        await sut.ToggleAsync(Date.AddDays(-1), SunnahPrayer.Witr);
        await sut.ToggleAsync(Date, SunnahPrayer.Witr);
        var today = await sut.GetDayAsync(Date);
        var stats = await sut.GetStatsAsync(Date.AddDays(-1), Date);

        // Assert
        Assert.Equal([SunnahPrayer.FajrBefore], today);
        Assert.Equal(2, stats.Total);
        Assert.Equal(12, stats.Possible);
        Assert.Equal(1, stats[SunnahPrayer.Witr]);
    }
}
