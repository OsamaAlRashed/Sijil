using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;

namespace Sijil.Agenda.Reminders;

/// <inheritdoc/>
public sealed class ReminderService(IEventStore store, IDateTimeProvider dateTimeProvider) : IReminderService
{
    public const int MaxDays = 366;

    private static readonly EventQuery RemindersStream = EventQuery.ForStream("reminders");

    /// <inheritdoc/>
    public async Task<SijilResult<RecurringReminder>> CreateAsync(ReminderRequest request, CancellationToken cancellationToken = default)
    {
        if (Validate(request) is { } problem)
            return SijilResult.Failed<RecurringReminder>(problem);

        var times = request.Times.Distinct().Order().ToList();
        var created = new ReminderCreated(Guid.CreateVersion7(dateTimeProvider.Now), request.Title.Trim(), times, request.Start, request.Days);
        var appended = await store.AppendAsync(created, cancellationToken);

        return appended.Map(_ => new RecurringReminder(created.ReminderId, created.Title, times, created.Start, created.Days, false));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecurringReminder>> GetAllAsync(bool includeFinished = false, CancellationToken cancellationToken = default)
    {
        var (reminders, _) = await ProjectAsync(cancellationToken);
        var today = dateTimeProvider.Today;

        return reminders.Values
            .Where(r => includeFinished || !r.IsFinished(today))
            .OrderBy(r => r.IsFinished(today))
            .ThenBy(r => r.Start)
            .ThenBy(r => r.Times[0])
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ReminderOccurrence>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var (reminders, done) = await ProjectAsync(cancellationToken);
        return Occurrences(reminders.Values, done, date).OrderBy(o => o.Time).ToList();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ReminderOccurrence>> GetUpcomingAsync(DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default)
    {
        var (reminders, done) = await ProjectAsync(cancellationToken);
        var zone = dateTimeProvider.TimeZone;
        var first = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(from, zone).DateTime);
        var last = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(until, zone).DateTime);

        var upcoming = new List<ReminderOccurrence>();
        for (var date = first; date <= last; date = date.AddDays(1))
            upcoming.AddRange(Occurrences(reminders.Values, done, date).Where(o => !o.IsDone && o.At > from && o.At <= until));

        return upcoming.OrderBy(o => o.At).ToList();
    }

    /// <inheritdoc/>
    public async Task<SijilResult<ReminderOccurrence>> MarkDoneAsync(Guid reminderId, DateOnly date, TimeOnly time, CancellationToken cancellationToken = default)
    {
        var (reminders, done) = await ProjectAsync(cancellationToken);

        if (!reminders.TryGetValue(reminderId, out var reminder))
            return SijilResult.Failed<ReminderOccurrence>("التذكير مو موجود.");

        if (!reminder.IsActiveOn(date) || !reminder.Times.Contains(time))
            return SijilResult.Failed<ReminderOccurrence>("هالوقت مو من أوقات التذكير.");

        var occurrence = Occurrence(reminder, date, time, isDone: true);

        // Already done (maybe on another device): nothing to record.
        if (done.Contains((reminderId, date, time)))
            return occurrence;

        var appended = await store.AppendAsync(new ReminderDone(reminderId, date, time), cancellationToken);
        return appended.Map(_ => occurrence);
    }

    /// <inheritdoc/>
    public async Task<SijilResult<ReminderOccurrence>> UnmarkDoneAsync(Guid reminderId, DateOnly date, TimeOnly time, CancellationToken cancellationToken = default)
    {
        var (reminders, done) = await ProjectAsync(cancellationToken);

        if (!reminders.TryGetValue(reminderId, out var reminder))
            return SijilResult.Failed<ReminderOccurrence>("التذكير مو موجود.");

        var occurrence = Occurrence(reminder, date, time, isDone: false);
        if (!done.Contains((reminderId, date, time)))
            return occurrence;

        var appended = await store.AppendAsync(new ReminderUndone(reminderId, date, time), cancellationToken);
        return appended.Map(_ => occurrence);
    }

    /// <inheritdoc/>
    public async Task<SijilResult<RecurringReminder>> EditAsync(Guid reminderId, ReminderRequest request, CancellationToken cancellationToken = default)
    {
        if (Validate(request) is { } problem)
            return SijilResult.Failed<RecurringReminder>(problem);

        var (reminders, _) = await ProjectAsync(cancellationToken);
        if (!reminders.TryGetValue(reminderId, out var reminder))
            return SijilResult.Failed<RecurringReminder>("التذكير مو موجود.");

        var times = request.Times.Distinct().Order().ToList();
        var edited = new ReminderEdited(reminderId, request.Title.Trim(), times, request.Start, request.Days);
        var appended = await store.AppendAsync(edited, cancellationToken);

        return appended.Map(_ => reminder with { Title = edited.Title, Times = times, Start = edited.Start, Days = edited.Days });
    }

    /// <inheritdoc/>
    public async Task<RecurringReminder?> GetAsync(Guid reminderId, CancellationToken cancellationToken = default)
        => (await ProjectAsync(cancellationToken)).Reminders.GetValueOrDefault(reminderId);

    private static string? Validate(ReminderRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return "التذكير بدو عنوان.";

        if (!request.Times.Any())
            return "حدد وقت واحد عالأقل.";

        return request.Days is < 1 or > MaxDays ? $"المدة لازم تكون بين يوم و{MaxDays} يوم." : null;
    }

    /// <inheritdoc/>
    public async Task<SijilResult<RecurringReminder>> StopAsync(Guid reminderId, CancellationToken cancellationToken = default)
    {
        var (reminders, _) = await ProjectAsync(cancellationToken);

        if (!reminders.TryGetValue(reminderId, out var reminder))
            return SijilResult.Failed<RecurringReminder>("التذكير مو موجود.");

        if (reminder.IsStopped)
            return reminder;

        var appended = await store.AppendAsync(new ReminderStopped(reminderId), cancellationToken);
        return appended.Map(_ => reminder with { IsStopped = true });
    }

    private IEnumerable<ReminderOccurrence> Occurrences(
        IEnumerable<RecurringReminder> reminders,
        HashSet<(Guid, DateOnly, TimeOnly)> done,
        DateOnly date)
        => reminders
            .Where(r => r.IsActiveOn(date))
            .SelectMany(r => r.Times.Select(t => Occurrence(r, date, t, done.Contains((r.Id, date, t)))));

    private ReminderOccurrence Occurrence(RecurringReminder reminder, DateOnly date, TimeOnly time, bool isDone)
    {
        var local = date.ToDateTime(time);
        var at = new DateTimeOffset(local, dateTimeProvider.TimeZone.GetUtcOffset(local));
        return new ReminderOccurrence(reminder.Id, reminder.Title, date, time, at, isDone);
    }

    private async Task<(Dictionary<Guid, RecurringReminder> Reminders, HashSet<(Guid, DateOnly, TimeOnly)> Done)> ProjectAsync(CancellationToken cancellationToken)
    {
        var events = await store.ReadEventsAsync(RemindersStream, cancellationToken);
        var reminders = new Dictionary<Guid, RecurringReminder>();
        var done = new HashSet<(Guid, DateOnly, TimeOnly)>();

        foreach (var recorded in events)
        {
            switch (recorded.Event)
            {
                case ReminderCreated c:
                    reminders[c.ReminderId] = new RecurringReminder(c.ReminderId, c.Title, c.Times, c.Start, c.Days, false);
                    break;
                case ReminderDone d:
                    done.Add((d.ReminderId, d.Date, d.Time));
                    break;
                case ReminderUndone u:
                    done.Remove((u.ReminderId, u.Date, u.Time));
                    break;
                case ReminderEdited e when reminders.TryGetValue(e.ReminderId, out var r0):
                    reminders[e.ReminderId] = r0 with { Title = e.Title, Times = e.Times, Start = e.Start, Days = e.Days };
                    break;
                case ReminderStopped s when reminders.TryGetValue(s.ReminderId, out var r):
                    reminders[s.ReminderId] = r with { IsStopped = true };
                    break;
            }
        }

        return (reminders, done);
    }
}
