using Sijil.Core.Results;

namespace Sijil.Agenda.Reminders;

/// <summary>
/// Repeating reminders: a medicine three times a day for ten days, water every two hours, and so on.
/// </summary>
public interface IReminderService
{
    Task<SijilResult<RecurringReminder>> CreateAsync(ReminderRequest request, CancellationToken cancellationToken = default);

    /// <summary>Reminders still running (or not started yet), soonest first. With <paramref name="includeFinished"/>, ended ones too.</summary>
    Task<IReadOnlyList<RecurringReminder>> GetAllAsync(bool includeFinished = false, CancellationToken cancellationToken = default);

    /// <summary>Every time on <paramref name="date"/>, in order.</summary>
    Task<IReadOnlyList<ReminderOccurrence>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>Times between two moments that aren't done yet: what should be scheduled as notifications.</summary>
    Task<IReadOnlyList<ReminderOccurrence>> GetUpcomingAsync(DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default);

    Task<SijilResult<ReminderOccurrence>> MarkDoneAsync(Guid reminderId, DateOnly date, TimeOnly time, CancellationToken cancellationToken = default);

    /// <summary>Unticks a time that was marked done by mistake.</summary>
    Task<SijilResult<ReminderOccurrence>> UnmarkDoneAsync(Guid reminderId, DateOnly date, TimeOnly time, CancellationToken cancellationToken = default);

    /// <summary>Changes a reminder: title, times, start and length. Times already done stay done.</summary>
    Task<SijilResult<RecurringReminder>> EditAsync(Guid reminderId, ReminderRequest request, CancellationToken cancellationToken = default);

    /// <summary>One reminder, or null.</summary>
    Task<RecurringReminder?> GetAsync(Guid reminderId, CancellationToken cancellationToken = default);

    Task<SijilResult<RecurringReminder>> StopAsync(Guid reminderId, CancellationToken cancellationToken = default);
}
