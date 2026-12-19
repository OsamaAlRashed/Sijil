using Sijil.Agenda.Models;
using Sijil.Core.Results;

namespace Sijil.Agenda.Abstractions;

/// <summary>
/// Appointments: scheduling, moving, completing, cancelling, and reading a day.
/// </summary>
public interface IAgendaService
{
    Task<SijilResult<ScheduleOutcome>> ScheduleAsync(AppointmentRequest request, CancellationToken cancellationToken = default);

    Task<SijilResult<Appointment>> RescheduleAsync(Guid appointmentId, DateTimeOffset start, DateTimeOffset end, CancellationToken cancellationToken = default);

    Task<SijilResult<Appointment>> CompleteAsync(Guid appointmentId, CancellationToken cancellationToken = default);

    Task<SijilResult<Appointment>> CancelAsync(Guid appointmentId, CancellationToken cancellationToken = default);

    /// <summary>The day's non-cancelled appointments, by start time.</summary>
    Task<IReadOnlyList<Appointment>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default);
}
