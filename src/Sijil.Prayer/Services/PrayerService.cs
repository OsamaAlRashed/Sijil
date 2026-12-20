using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Events;
using Sijil.Prayer.Models;

namespace Sijil.Prayer.Services;

/// <inheritdoc/>
public sealed class PrayerService(
    IEventStore store,
    IPrayerTimesProvider timesProvider,
    IReminderPlanner planner,
    IReminderScheduler scheduler,
    IDateTimeProvider dateTimeProvider) : IPrayerService
{
    private const string Stream = "prayer";

    /// <inheritdoc/>
    public async Task<SijilResult<PrayerDayOverview>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var times = timesProvider.GetTimes(date);
        if (times.IsFailed)
            return SijilResult.Failed<PrayerDayOverview>(times.Message);

        var prayedAt = await GetPrayedAtAsync(date, cancellationToken);

        var statuses = Enum.GetValues<PrayerName>()
            .Select(p => new PrayerStatus(p, times.Value.StartOf(p), prayedAt.TryGetValue(p, out var at) ? at : null) { End = times.Value.EndOf(p) })
            .ToList();

        return new PrayerDayOverview(times.Value, statuses);
    }

    /// <inheritdoc/>
    public async Task<SijilResult<PrayerStatus>> MarkAsPrayedAsync(
        PrayerName prayer,
        DateOnly? date = null,
        DateTimeOffset? prayedAt = null,
        CancellationToken cancellationToken = default)
    {
        var day = date ?? dateTimeProvider.Today;
        var now = dateTimeProvider.Now;
        var at = prayedAt is { } given && given < now ? given : now;

        var overview = await GetDayAsync(day, cancellationToken);
        if (overview.IsFailed)
            return SijilResult.Failed<PrayerStatus>(overview.Message);

        var status = overview.Value[prayer];

        if (status.Adhan > now)
            return SijilResult.Failed<PrayerStatus>($"وقت {prayer.ToArabic()} لسا ما دخل.");

        if (status.IsPrayed)
            return status;

        if (at < status.Adhan)
            at = status.Adhan;

        var appended = await store.AppendAsync(new PrayerMarked(day, prayer, at), cancellationToken);
        if (appended.IsFailed)
            return SijilResult.Failed<PrayerStatus>(appended.Message);

        await scheduler.CancelAsync(day, prayer, cancellationToken);

        return status with { PrayedAt = at };
    }

    /// <inheritdoc/>
    public async Task<SijilResult<PrayerStatus>> UnmarkAsync(
        PrayerName prayer,
        DateOnly? date = null,
        CancellationToken cancellationToken = default)
    {
        var day = date ?? dateTimeProvider.Today;

        var overview = await GetDayAsync(day, cancellationToken);
        if (overview.IsFailed)
            return SijilResult.Failed<PrayerStatus>(overview.Message);

        var status = overview.Value[prayer];
        if (!status.IsPrayed)
            return status;

        var appended = await store.AppendAsync(new PrayerUnmarked(day, prayer), cancellationToken);
        if (appended.IsFailed)
            return SijilResult.Failed<PrayerStatus>(appended.Message);

        await RefreshRemindersAsync(day, cancellationToken);

        return status with { PrayedAt = null };
    }

    /// <inheritdoc/>
    public async Task<SijilResult<ScheduledReminder>> SnoozeAsync(
        PrayerName prayer,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        if (duration <= TimeSpan.Zero)
            return SijilResult.Failed<ScheduledReminder>("مدة التأجيل لازم تكون أكبر من صفر.");

        var day = dateTimeProvider.Today;
        var until = dateTimeProvider.Now + duration;

        var appended = await store.AppendAsync(new PrayerSnoozed(day, prayer, until), cancellationToken);
        if (appended.IsFailed)
            return SijilResult.Failed<ScheduledReminder>(appended.Message);

        var refreshed = await RefreshRemindersAsync(day, cancellationToken);
        if (refreshed.IsFailed)
            return SijilResult.Failed<ScheduledReminder>(refreshed.Message);

        return SnoozedReminder(day, prayer, until);
    }

    /// <inheritdoc/>
    public async Task<SijilResult<IReadOnlyList<ScheduledReminder>>> RefreshRemindersAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var overview = await GetDayAsync(date, cancellationToken);
        if (overview.IsFailed)
            return SijilResult.Failed<IReadOnlyList<ScheduledReminder>>(overview.Message);

        var now = dateTimeProvider.Now;
        var prayed = overview.Value.Prayers.Where(p => p.IsPrayed).Select(p => p.Prayer).ToHashSet();

        var snoozes = (await store.ReadAsync<PrayerSnoozed>(WindowOf(date), cancellationToken))
            .Select(r => r.Event)
            .Where(s => s.Date == date && s.Until > now && !prayed.Contains(s.Prayer))
            .GroupBy(s => s.Prayer)
            .Select(g => SnoozedReminder(date, g.Key, g.Max(s => s.Until)));

        IReadOnlyList<ScheduledReminder> reminders = planner.Plan(overview.Value.Times, prayed, now)
            .Concat(snoozes)
            .OrderBy(r => r.At)
            .ToList();

        await scheduler.ReplaceAsync(date, reminders, cancellationToken);

        return SijilResult.Success(reminders);
    }

    /// <summary>
    /// Replays marks and undos for <paramref name="date"/>: the latest one for each prayer wins.
    /// </summary>
    private async Task<Dictionary<PrayerName, DateTimeOffset>> GetPrayedAtAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var events = await store.ReadEventsAsync(WindowOf(date), cancellationToken);
        var result = new Dictionary<PrayerName, DateTimeOffset>();

        foreach (var recorded in events)
        {
            switch (recorded.Event)
            {
                case PrayerMarked e when e.Date == date:
                    result[e.Prayer] = e.PrayedAt;
                    break;

                case PrayerUnmarked e when e.Date == date:
                    result.Remove(e.Prayer);
                    break;
            }
        }

        return result;
    }

    /// <summary>
    /// Events about a day can be recorded until the next morning (Isha after midnight), so read two days.
    /// </summary>
    private EventQuery WindowOf(DateOnly date)
    {
        var start = date.ToDateTime(TimeOnly.MinValue);
        var offset = dateTimeProvider.TimeZone.GetUtcOffset(start);
        var from = new DateTimeOffset(start, offset);

        return new EventQuery { Stream = Stream, From = from, To = from.AddDays(2) };
    }

    private static ScheduledReminder SnoozedReminder(DateOnly date, PrayerName prayer, DateTimeOffset at)
        => new(date, prayer, ReminderLevel.Snoozed, at, PlaySound: false, Persistent: false);
}
