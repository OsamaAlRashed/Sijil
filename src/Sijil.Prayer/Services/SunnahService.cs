using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Events;
using Sijil.Prayer.Models;

namespace Sijil.Prayer.Services;

/// <inheritdoc/>
public sealed class SunnahService(IEventStore store) : ISunnahService
{
    private static readonly EventQuery PrayerStream = EventQuery.ForStream("prayer");

    /// <inheritdoc/>
    public async Task<IReadOnlySet<SunnahPrayer>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default)
        => (await ProjectAsync(date, date, cancellationToken)).GetValueOrDefault(date) ?? new HashSet<SunnahPrayer>();

    /// <inheritdoc/>
    public async Task<SijilResult<bool>> ToggleAsync(DateOnly date, SunnahPrayer sunnah, CancellationToken cancellationToken = default)
    {
        var prayed = (await GetDayAsync(date, cancellationToken)).Contains(sunnah);
        var appended = prayed
            ? await store.AppendAsync(new SunnahUnmarked(date, sunnah), cancellationToken)
            : await store.AppendAsync(new SunnahMarked(date, sunnah), cancellationToken);
        return appended.Map(_ => !prayed);
    }

    /// <inheritdoc/>
    public async Task<SunnahStats> GetStatsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var days = await ProjectAsync(from, to, cancellationToken);
        var counts = SunnahPrayers.All.ToDictionary(s => s, s => days.Values.Count(d => d.Contains(s)));

        // Days before the first sunnah ever ticked aren't counted against it: that's before the user started tracking.
        var events = await store.ReadAsync<SunnahMarked>(PrayerStream, cancellationToken);
        var start = events.Count == 0 ? to : DateOnlyMax(from, events.Min(e => e.Event.Date));
        return new SunnahStats(events.Count == 0 ? 0 : Math.Max(0, to.DayNumber - start.DayNumber + 1), counts);
    }

    private static DateOnly DateOnlyMax(DateOnly a, DateOnly b) => a > b ? a : b;

    private async Task<Dictionary<DateOnly, HashSet<SunnahPrayer>>> ProjectAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var events = await store.ReadEventsAsync(PrayerStream, cancellationToken);
        var days = new Dictionary<DateOnly, HashSet<SunnahPrayer>>();

        foreach (var recorded in events)
        {
            switch (recorded.Event)
            {
                case SunnahMarked m when m.Date >= from && m.Date <= to:
                    (days.TryGetValue(m.Date, out var set) ? set : days[m.Date] = []).Add(m.Sunnah);
                    break;
                case SunnahUnmarked u when days.TryGetValue(u.Date, out var day):
                    day.Remove(u.Sunnah);
                    break;
            }
        }

        return days;
    }
}
