using Sijil.Core.Events;

namespace Sijil.Agenda.Events;

[SijilEvent("agenda.scheduled")]
public sealed record AppointmentScheduled(
    Guid AppointmentId,
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? Place,
    string? Note,
    TimeSpan? RemindBefore) : ISijilEvent;

[SijilEvent("agenda.rescheduled")]
public sealed record AppointmentRescheduled(Guid AppointmentId, DateTimeOffset Start, DateTimeOffset End) : ISijilEvent;

[SijilEvent("agenda.completed")]
public sealed record AppointmentCompleted(Guid AppointmentId) : ISijilEvent;

[SijilEvent("agenda.cancelled")]
public sealed record AppointmentCancelled(Guid AppointmentId) : ISijilEvent;
