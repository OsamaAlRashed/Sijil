using Microsoft.Extensions.DependencyInjection;
using Sijil.Core.Abstractions;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.DependencyInjection;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Events;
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
