using Sijil.Agenda.Models;

namespace Sijil.Commands.Models;

public enum CommandKind
{
    Note = 1,
    Appointment = 2,
    Task = 3,
    Wird = 4,
    Reminder = 5,
}

/// <summary>
/// What the command bar understood, before anything is saved. The UI shows it as "فهمت عليك".
/// </summary>
public sealed record ParsedCommand
{
    public required CommandKind Kind { get; init; }

    public required string Title { get; init; }

    public string? Body { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public DateOnly? Date { get; init; }

    public DateTimeOffset? Start { get; init; }

    public DateTimeOffset? End { get; init; }

    /// <summary>For tasks: the deadline ("قبل المغرب").</summary>
    public DateTimeOffset? Due { get; init; }

    public string? Place { get; init; }

    public string? With { get; init; }

    /// <summary>For the wird: read up to this page. Null means "today's portion".</summary>
    public int? ToPage { get; init; }

    /// <summary>
    /// The parser could run it but left schedule-like words in the title ("…الصبح", "…لعشر ايام"):
    /// worth a second look, or handing to Claude to read.
    /// </summary>
    public bool IsUnclear { get; init; }

    /// <summary>For repeating reminders: the times of day.</summary>
    public IReadOnlyList<TimeOnly> Times { get; init; } = [];

    /// <summary>For repeating reminders: how many days, or null for "until I stop it".</summary>
    public int? Days { get; init; }

    /// <summary>For appointments: prayers that fall inside it.</summary>
    public IReadOnlyList<PrayerConflict> Conflicts { get; init; } = [];

    /// <summary>What's missing before this can be saved (e.g. an appointment without a time).</summary>
    public string? Problem { get; init; }

    public bool CanExecute => Problem is null;
}

/// <summary>
/// What was saved.
/// </summary>
public sealed record CommandOutcome(ParsedCommand Command, Guid? CreatedId);
