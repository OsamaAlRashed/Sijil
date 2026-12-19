using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sijil.Core.Abstractions;
using Sijil.Core.DependencyInjection;
using Sijil.Core.Results;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;

namespace Sijil.Tests.Shared;

/// <summary>
/// A clock the test controls. Always in Dubai's offset (+04:00), with no daylight saving.
/// </summary>
public sealed class FakeDateTimeProvider(DateTimeOffset now) : IDateTimeProvider
{
    public static readonly TimeSpan DubaiOffset = TimeSpan.FromHours(4);

    public DateTimeOffset Now { get; set; } = now;

    public TimeZoneInfo TimeZone { get; } =
        TimeZoneInfo.CreateCustomTimeZone("Test/Dubai", DubaiOffset, "Dubai", "Dubai");

    public void Advance(TimeSpan by) => Now += by;

    public static DateTimeOffset At(int year, int month, int day, int hour, int minute)
        => new(year, month, day, hour, minute, 0, DubaiOffset);
}

/// <summary>
/// Remembers what was scheduled and cancelled, instead of showing notifications.
/// </summary>
public sealed class FakeReminderScheduler : IReminderScheduler
{
    public List<ScheduledReminder> Pending { get; } = [];

    public List<(DateOnly Date, PrayerName Prayer)> Cancelled { get; } = [];

    public Task ReplaceAsync(DateOnly date, IReadOnlyList<ScheduledReminder> reminders, CancellationToken cancellationToken = default)
    {
        Pending.RemoveAll(r => r.Date == date);
        Pending.AddRange(reminders);
        return Task.CompletedTask;
    }

    public Task CancelAsync(DateOnly date, PrayerName prayer, CancellationToken cancellationToken = default)
    {
        Cancelled.Add((date, prayer));
        Pending.RemoveAll(r => r.Date == date && r.Prayer == prayer);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Fixed prayer times shaped like a Dubai winter day, so tests don't depend on astronomy.
/// </summary>
public sealed class FakePrayerTimesProvider : IPrayerTimesProvider
{
    public SijilResult<PrayerDay> GetTimes(DateOnly date) => Day(date);

    public static PrayerDay Day(DateOnly date)
    {
        DateTimeOffset T(int h, int m, int addDays = 0)
            => new(date.AddDays(addDays).ToDateTime(new TimeOnly(h, m)), FakeDateTimeProvider.DubaiOffset);

        return PrayerDay.Create(date,
            fajr: T(5, 36), sunrise: T(6, 56), dhuhr: T(12, 22), asr: T(15, 20),
            maghrib: T(17, 39), isha: T(18, 58), nextFajr: T(5, 37, addDays: 1)).Value!;
    }
}

/// <summary>
/// An <see cref="IOptionsMonitor{TOptions}"/> over a fixed value, for constructing services by hand.
/// </summary>
public sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue => value;

    public T Get(string? name) => value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

/// <summary>
/// Builds a service provider the way the app does, with an in-memory log and a fake clock.
/// </summary>
public static class TestHost
{
    public static (ServiceProvider Services, FakeDateTimeProvider Clock) Create(
        DateTimeOffset now,
        Action<IServiceCollection>? configure = null,
        string deviceId = "test-device")
    {
        var clock = new FakeDateTimeProvider(now);
        var services = new ServiceCollection();

        services.AddSingleton<IDateTimeProvider>(clock);
        services.AddSijilCore(o => o.DeviceId = deviceId);
        services.AddSijilInMemoryStore();
        configure?.Invoke(services);

        return (services.BuildServiceProvider(), clock);
    }
}
