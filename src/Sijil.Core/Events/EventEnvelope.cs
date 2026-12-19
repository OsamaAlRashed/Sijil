namespace Sijil.Core.Events;

/// <summary>
/// One line of the log: the serialized event plus everything needed to store, order and sync it.
/// </summary>
/// <param name="Id">Time-ordered unique id (UUID v7). Merging logs from several devices relies on it.</param>
/// <param name="Type">The event name, e.g. <c>prayer.marked</c>.</param>
/// <param name="Version">The schema version of <paramref name="Payload"/>.</param>
/// <param name="Stream">The stream (module) the event belongs to.</param>
/// <param name="OccurredAt">When it was recorded, with the user's offset at that moment.</param>
/// <param name="DeviceId">The device that recorded it.</param>
/// <param name="Payload">The event as JSON.</param>
public sealed record EventEnvelope(
    Guid Id,
    string Type,
    int Version,
    string Stream,
    DateTimeOffset OccurredAt,
    string DeviceId,
    string Payload);

/// <summary>
/// An event read back from the log, together with its envelope.
/// </summary>
public sealed record RecordedEvent<TEvent>(EventEnvelope Envelope, TEvent Event)
    where TEvent : class, ISijilEvent;
