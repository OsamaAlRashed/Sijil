using Sijil.Core.Events;

namespace Sijil.Agenda.Reminders;

/// <summary>A reminder that repeats every day at <paramref name="Times"/>, from <paramref name="Start"/> for <paramref name="Days"/> days (or until stopped).</summary>
[SijilEvent("reminders.created")]
public sealed record ReminderCreated(Guid ReminderId, string Title, IReadOnlyList<TimeOnly> Times, DateOnly Start, int? Days) : ISijilEvent;

/// <summary>One time of one day was done ("أخدته"). Keyed by local date and time, so every device agrees.</summary>
[SijilEvent("reminders.done")]
public sealed record ReminderDone(Guid ReminderId, DateOnly Date, TimeOnly Time) : ISijilEvent;

[SijilEvent("reminders.stopped")]
public sealed record ReminderStopped(Guid ReminderId) : ISijilEvent;

/// <summary>A time ticked by mistake, unticked.</summary>
[SijilEvent("reminders.undone")]
public sealed record ReminderUndone(Guid ReminderId, DateOnly Date, TimeOnly Time) : ISijilEvent;

/// <summary>A reminder's title, times, start or length changed.</summary>
[SijilEvent("reminders.edited")]
public sealed record ReminderEdited(Guid ReminderId, string Title, IReadOnlyList<TimeOnly> Times, DateOnly Start, int? Days) : ISijilEvent;
