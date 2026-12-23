using Sijil.Core.Results;

namespace Sijil.Agenda.Tasks;

/// <summary>
/// The day's to-dos. Unfinished ones from earlier days carry over to today.
/// </summary>
public interface ITaskService
{
    Task<SijilResult<TodoItem>> AddAsync(string title, DateOnly? date = null, DateTimeOffset? due = null, CancellationToken cancellationToken = default);

    Task<SijilResult<TodoItem>> CompleteAsync(Guid taskId, CancellationToken cancellationToken = default);

    Task<SijilResult<TodoItem>> ReopenAsync(Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>Changes the wording, the day or the time of a task.</summary>
    Task<SijilResult<TodoItem>> EditAsync(Guid taskId, string title, DateOnly date, DateTimeOffset? due, CancellationToken cancellationToken = default);

    Task<SijilResult<TodoItem>> RemoveAsync(Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>Tasks finished in the last <paramref name="days"/> days (today included), newest first.</summary>
    Task<IReadOnlyList<TodoItem>> GetCompletedAsync(int days, CancellationToken cancellationToken = default);

    /// <summary>
    /// The tasks of <paramref name="date"/>. For today, unfinished tasks from earlier days are included,
    /// and so are earlier tasks finished today (so ticking one doesn't make it vanish).
    /// </summary>
    Task<IReadOnlyList<TodoItem>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default);
}
