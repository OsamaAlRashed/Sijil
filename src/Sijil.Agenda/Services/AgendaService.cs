using Sijil.Agenda.Abstractions;
using Sijil.Agenda.Events;
using Sijil.Agenda.Models;
using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;
using Sijil.Prayer.Abstractions;

namespace Sijil.Agenda.Services;

/// <inheritdoc/>
public sealed class AgendaService(
    IEventStore store,
    IPrayerTimesProvider prayerTimes,
    IDateTimeProvider dateTimeProvider) : IAgendaService
{
    private static readonly EventQuery AgendaStream = EventQuery.ForStream("agenda");

    /// <inheritdoc/>
    public async Task<SijilResult<ScheduleOutcome>> ScheduleAsync(AppointmentRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return SijilResult.Failed<ScheduleOutcome>("الموعد بدو عنوان.");

        if (request.End <= request.Start)
            return SijilResult.Failed<ScheduleOutcome>("لازم الموعد يخلص بعد ما يبلّش.");

        var scheduled = new AppointmentScheduled(
            Guid.CreateVersion7(dateTimeProvider.Now),
            request.Title.Trim(),
            request.Start,
            request.End,
            request.Place?.Trim(),
            request.Note?.Trim(),
            request.RemindBefore);

        var appended = await store.AppendAsync(scheduled, cancellationToken);
        if (appended.IsFailed)
            return SijilResult.Failed<ScheduleOutcome>(appended.Message);

        var appointment = Apply(scheduled);

        return new ScheduleOutcome(appointment, FindConflicts(appointment));
    }

    /// <inheritdoc/>
    public async Task<SijilResult<Appointment>> RescheduleAsync(
        Guid appointmentId,
        DateTimeOffset start,
        DateTimeOffset end,
        CancellationToken cancellationToken = default)
    {
        if (end <= start)
            return SijilResult.Failed<Appointment>("لازم الموعد يخلص بعد ما يبلّش.");

        return await ChangeAsync(
            appointmentId,
            new AppointmentRescheduled(appointmentId, start, end),
            a => a with { Start = start, End = end },
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<SijilResult<Appointment>> CompleteAsync(Guid appointmentId, CancellationToken cancellationToken = default)
        => ChangeAsync(appointmentId, new AppointmentCompleted(appointmentId),
            a => a with { Status = AppointmentStatus.Completed }, cancellationToken);

    /// <inheritdoc/>
    public Task<SijilResult<Appointment>> CancelAsync(Guid appointmentId, CancellationToken cancellationToken = default)
        => ChangeAsync(appointmentId, new AppointmentCancelled(appointmentId),
            a => a with { Status = AppointmentStatus.Cancelled }, cancellationToken);

    /// <inheritdoc/>
    public async Task<SijilResult<ScheduleOutcome>> EditAsync(Guid appointmentId, AppointmentRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return SijilResult.Failed<ScheduleOutcome>("الموعد بدو عنوان.");

        if (request.End <= request.Start)
            return SijilResult.Failed<ScheduleOutcome>("لازم الموعد يخلص بعد ما يبلّش.");

        var edited = new AppointmentEdited(
            appointmentId, request.Title.Trim(), request.Start, request.End, request.Place?.Trim(), request.Note?.Trim(), request.RemindBefore);

        var changed = await ChangeAsync(appointmentId, edited, a => Apply(a, edited), cancellationToken);
        return changed.Map(a => new ScheduleOutcome(a, FindConflicts(a)));
    }

    /// <inheritdoc/>
    public async Task<Appointment?> GetAsync(Guid appointmentId, CancellationToken cancellationToken = default)
        => (await ProjectAsync(cancellationToken)).GetValueOrDefault(appointmentId);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Appointment>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var all = await ProjectAsync(cancellationToken);

        return all.Values
            .Where(a => a.Status != AppointmentStatus.Cancelled)
            .Where(a => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(a.Start, dateTimeProvider.TimeZone).DateTime) == date)
            .OrderBy(a => a.Start)
            .ToList();
    }

    private async Task<SijilResult<Appointment>> ChangeAsync<TEvent>(
        Guid appointmentId,
        TEvent change,
        Func<Appointment, Appointment> apply,
        CancellationToken cancellationToken)
        where TEvent : class, ISijilEvent
    {
        var all = await ProjectAsync(cancellationToken);

        if (!all.TryGetValue(appointmentId, out var appointment))
            return SijilResult.Failed<Appointment>("الموعد مو موجود.");

        if (appointment.Status == AppointmentStatus.Cancelled)
            return SijilResult.Failed<Appointment>("هالموعد ملغى.");

        var appended = await store.AppendAsync(change, cancellationToken);

        return appended.Map(_ => apply(appointment));
    }

    /// <summary>
    /// Replays the whole agenda stream. A personal agenda is small; if it grows, this becomes a cached read model.
    /// </summary>
    private async Task<Dictionary<Guid, Appointment>> ProjectAsync(CancellationToken cancellationToken)
    {
        var events = await store.ReadEventsAsync(AgendaStream, cancellationToken);
        var result = new Dictionary<Guid, Appointment>();

        foreach (var recorded in events)
        {
            switch (recorded.Event)
            {
                case AppointmentScheduled e:
                    result[e.AppointmentId] = Apply(e);
                    break;

                case AppointmentRescheduled e when result.TryGetValue(e.AppointmentId, out var a):
                    result[a.Id] = a with { Start = e.Start, End = e.End };
                    break;

                case AppointmentEdited e when result.TryGetValue(e.AppointmentId, out var a):
                    result[a.Id] = Apply(a, e);
                    break;

                case AppointmentCompleted e when result.TryGetValue(e.AppointmentId, out var a):
                    result[a.Id] = a with { Status = AppointmentStatus.Completed };
                    break;

                case AppointmentCancelled e when result.TryGetValue(e.AppointmentId, out var a):
                    result[a.Id] = a with { Status = AppointmentStatus.Cancelled };
                    break;
            }
        }

        return result;
    }

    private IReadOnlyList<PrayerConflict> FindConflicts(Appointment appointment)
    {
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(appointment.Start, dateTimeProvider.TimeZone).DateTime);
        var times = prayerTimes.GetTimes(date);

        return times.IsSucceeded
            ? PrayerConflictDetector.Find(appointment.Start, appointment.End, times.Value)
            : [];
    }

    private static Appointment Apply(Appointment appointment, AppointmentEdited e)
        => appointment with { Title = e.Title, Start = e.Start, End = e.End, Place = e.Place, Note = e.Note, RemindBefore = e.RemindBefore };

    private static Appointment Apply(AppointmentScheduled e)
        => new(e.AppointmentId, e.Title, e.Start, e.End, e.Place, e.Note, e.RemindBefore, AppointmentStatus.Upcoming);
}
