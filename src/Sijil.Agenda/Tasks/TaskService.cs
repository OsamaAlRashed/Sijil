using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;

namespace Sijil.Agenda.Tasks;

/// <inheritdoc/>
public sealed class TaskService(IEventStore store, IDateTimeProvider dateTimeProvider) : ITaskService
{
    private static readonly EventQuery TasksStream = EventQuery.ForStream("tasks");

    /// <inheritdoc/>
    public async Task<SijilResult<TodoItem>> AddAsync(
        string title,
        DateOnly? date = null,
        DateTimeOffset? due = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title))
            return SijilResult.Failed<TodoItem>("المهمة بدها عنوان.");

        var added = new TaskAdded(
            Guid.CreateVersion7(dateTimeProvider.Now),
            title.Trim(),
            date ?? dateTimeProvider.Today,
            due);

        var appended = await store.AppendAsync(added, cancellationToken);

        return appended.Map(_ => new TodoItem(added.TaskId, added.Title, added.Date, added.Due, false, null));
    }

    /// <inheritdoc/>
    public Task<SijilResult<TodoItem>> CompleteAsync(Guid taskId, CancellationToken cancellationToken = default)
        => ChangeAsync(taskId, new TaskCompleted(taskId), (t, at) => t with { IsDone = true, CompletedAt = at }, cancellationToken);

    /// <inheritdoc/>
    public Task<SijilResult<TodoItem>> ReopenAsync(Guid taskId, CancellationToken cancellationToken = default)
        => ChangeAsync(taskId, new TaskReopened(taskId), (t, _) => t with { IsDone = false, CompletedAt = null }, cancellationToken);

    /// <inheritdoc/>
    public Task<SijilResult<TodoItem>> EditAsync(Guid taskId, string title, DateOnly date, DateTimeOffset? due, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(title)
            ? Task.FromResult(SijilResult.Failed<TodoItem>("المهمة بدها نص."))
            : ChangeAsync(taskId, new TaskEdited(taskId, title.Trim(), date, due), (t, _) => t with { Title = title.Trim(), Date = date, Due = due }, cancellationToken);

    /// <inheritdoc/>
    public Task<SijilResult<TodoItem>> RemoveAsync(Guid taskId, CancellationToken cancellationToken = default)
        => ChangeAsync(taskId, new TaskRemoved(taskId), (t, _) => t, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TodoItem>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var all = await ProjectAsync(cancellationToken);
        var today = dateTimeProvider.Today;

        return all.Values
            .Where(t => t.Date == date || (date == today && t.Date < today && (!t.IsDone || LocalDay(t.CompletedAt) == today)))
            .OrderBy(t => t.IsDone)
            .ThenBy(t => t.Due ?? DateTimeOffset.MaxValue)
            .ThenBy(t => t.Date)
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TodoItem>> GetCompletedAsync(int days, CancellationToken cancellationToken = default)
    {
        var all = await ProjectAsync(cancellationToken);
        var since = dateTimeProvider.Today.AddDays(-Math.Max(0, days - 1));

        return all.Values
            .Where(t => t.IsDone && LocalDay(t.CompletedAt) >= since)
            .OrderByDescending(t => t.CompletedAt)
            .ToList();
    }

    private DateOnly? LocalDay(DateTimeOffset? at)
        => at is { } a ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(a, dateTimeProvider.TimeZone).DateTime) : null;

    private async Task<SijilResult<TodoItem>> ChangeAsync<TEvent>(
        Guid taskId,
        TEvent change,
        Func<TodoItem, DateTimeOffset, TodoItem> apply,
        CancellationToken cancellationToken)
        where TEvent : class, ISijilEvent
    {
        var all = await ProjectAsync(cancellationToken);

        if (!all.TryGetValue(taskId, out var task))
            return SijilResult.Failed<TodoItem>("المهمة مو موجودة.");

        var appended = await store.AppendAsync(change, cancellationToken);

        return appended.Map(envelope => apply(task, envelope.OccurredAt));
    }

    private async Task<Dictionary<Guid, TodoItem>> ProjectAsync(CancellationToken cancellationToken)
    {
        var events = await store.ReadEventsAsync(TasksStream, cancellationToken);
        var tasks = new Dictionary<Guid, TodoItem>();

        foreach (var (envelope, @event) in events)
        {
            switch (@event)
            {
                case TaskAdded e:
                    tasks[e.TaskId] = new TodoItem(e.TaskId, e.Title, e.Date, e.Due, false, null);
                    break;

                case TaskEdited e when tasks.TryGetValue(e.TaskId, out var t):
                    tasks[e.TaskId] = t with { Title = e.Title, Date = e.Date, Due = e.Due };
                    break;

                case TaskCompleted e when tasks.TryGetValue(e.TaskId, out var t):
                    tasks[t.Id] = t with { IsDone = true, CompletedAt = envelope.OccurredAt };
                    break;

                case TaskReopened e when tasks.TryGetValue(e.TaskId, out var t):
                    tasks[t.Id] = t with { IsDone = false, CompletedAt = null };
                    break;

                case TaskRemoved e:
                    tasks.Remove(e.TaskId);
                    break;
            }
        }

        return tasks;
    }
}
