using Sijil.Prayer.Enums;

namespace Sijil.Agenda.Models;

public enum AppointmentStatus
{
    Upcoming = 1,
    Completed = 2,
    Cancelled = 3,
}

/// <summary>
/// An appointment as it stands after replaying its events.
/// </summary>
public sealed record Appointment(
    Guid Id,
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Place,
    string? Note,
    TimeSpan? RemindBefore,
    AppointmentStatus Status)
{
    public TimeSpan Duration => End - Start;
}

/// <summary>
/// What the user typed or filled in to create an appointment.
/// </summary>
public sealed record AppointmentRequest(
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Place = null,
    string? Note = null,
    TimeSpan? RemindBefore = null);

/// <summary>
/// A prayer whose adhan falls inside an appointment, with a suggested start right after it.
/// </summary>
public sealed record PrayerConflict(PrayerName Prayer, DateTimeOffset Adhan, DateTimeOffset SuggestedStart);

/// <summary>
/// The result of scheduling: the appointment, and any prayers it overlaps so the UI can offer to move it.
/// </summary>
public sealed record ScheduleOutcome(Appointment Appointment, IReadOnlyList<PrayerConflict> Conflicts)
{
    public bool HasConflicts => Conflicts.Count > 0;
}
