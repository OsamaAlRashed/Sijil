using Sijil.Agenda.Abstractions;
using Sijil.Agenda.Models;
using Sijil.Agenda.Reminders;
using Sijil.Agenda.Services;
using Sijil.Agenda.Tasks;
using Sijil.Commands.Models;
using Sijil.Commands.Parsing;
using Sijil.Core.Abstractions;
using Sijil.Core.Results;
using Sijil.Notes.Abstractions;
using Sijil.Prayer.Abstractions;
using Sijil.Quran.Abstractions;

namespace Sijil.Commands.Services;

/// <summary>
/// The command bar: preview what a line means, then do it.
/// </summary>
public interface ICommandService
{
    /// <summary>Understands <paramref name="input"/> without saving anything (for the live preview).</summary>
    ParsedCommand Preview(string input);

    Task<SijilResult<CommandOutcome>> ExecuteAsync(string input, CancellationToken cancellationToken = default);

    Task<SijilResult<CommandOutcome>> ExecuteAsync(ParsedCommand command, CancellationToken cancellationToken = default);
}

/// <inheritdoc/>
public sealed class CommandService(
    IAgendaService agenda,
    ITaskService tasks,
    IReminderService reminders,
    INotesService notes,
    IWirdService wird,
    IPrayerTimesProvider prayerTimes,
    IDateTimeProvider dateTimeProvider) : ICommandService
{
    /// <inheritdoc/>
    public ParsedCommand Preview(string input)
    {
        var parsed = CommandParser.Parse(input, dateTimeProvider.Now, PrayerDayOrNull);

        if (parsed is { Kind: CommandKind.Appointment, Start: { } start, End: { } end, Date: { } date }
            && PrayerDayOrNull(date) is { } day)
        {
            return parsed with { Conflicts = PrayerConflictDetector.Find(start, end, day) };
        }

        return parsed;
    }

    /// <inheritdoc/>
    public Task<SijilResult<CommandOutcome>> ExecuteAsync(string input, CancellationToken cancellationToken = default)
        => ExecuteAsync(Preview(input), cancellationToken);

    /// <inheritdoc/>
    public async Task<SijilResult<CommandOutcome>> ExecuteAsync(ParsedCommand command, CancellationToken cancellationToken = default)
    {
        if (!command.CanExecute)
            return SijilResult.Failed<CommandOutcome>(command.Problem!);

        switch (command.Kind)
        {
            case CommandKind.Appointment:
                var scheduled = await agenda.ScheduleAsync(
                    new AppointmentRequest(command.Title, command.Start!.Value, command.End!.Value, command.Place),
                    cancellationToken);
                return scheduled.Map(o => new CommandOutcome(command with { Conflicts = o.Conflicts }, o.Appointment.Id));

            case CommandKind.Task:
                var added = await tasks.AddAsync(command.Title, command.Date, command.Due, cancellationToken);
                return added.Map(t => new CommandOutcome(command, t.Id));

            case CommandKind.Reminder:
                var created = await reminders.CreateAsync(
                    new ReminderRequest(command.Title, command.Times, command.Date ?? dateTimeProvider.Today, command.Days),
                    cancellationToken);
                return created.Map(r => new CommandOutcome(command, r.Id));

            case CommandKind.Wird:
                var progress = await wird.GetProgressAsync(dateTimeProvider.Today, cancellationToken);
                if (progress.IsFailed)
                    return SijilResult.Failed<CommandOutcome>(progress.Message);

                var remainingToday = Math.Max(1, progress.Value.Plan.PagesPerDay - progress.Value.PagesReadToday);
                var toPage = command.ToPage ?? progress.Value.NextPage + remainingToday - 1;
                var read = await wird.ReadUntilAsync(Math.Min(toPage, Quran.Models.Mushaf.PageCount), cancellationToken);
                return read.Map(_ => new CommandOutcome(command with { ToPage = toPage }, null));

            default:
                var note = await notes.CaptureAsync(command.Title, command.Body ?? string.Empty, command.Tags, cancellationToken: cancellationToken);
                return note.Map(n => new CommandOutcome(command, n.Id));
        }
    }

    private Prayer.Models.PrayerDay? PrayerDayOrNull(DateOnly date)
    {
        var times = prayerTimes.GetTimes(date);
        return times.IsSucceeded ? times.Value : null;
    }
}
