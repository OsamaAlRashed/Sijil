using Sijil.Core.Events;
using Sijil.Core.Results;

namespace Sijil.Core.Abstractions;

/// <summary>
/// The append-only log of everything that happens in Sijil.
/// Modules write facts here; screens, reports, sync and the Claude summary read from here.
/// </summary>
public interface IEventStore
{
    /// <summary>Raised after an event is appended or imported, so screens can refresh.</summary>
    event EventHandler<EventEnvelope>? EventRecorded;

    /// <summary>Appends a new fact that happened on this device now.</summary>
    Task<SijilResult<EventEnvelope>> AppendAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        where TEvent : class, ISijilEvent;

    /// <summary>Reads raw envelopes, ordered by time.</summary>
    Task<IReadOnlyList<EventEnvelope>> ReadAsync(EventQuery query, CancellationToken cancellationToken = default);

    /// <summary>Reads and deserializes the events of one type, ordered by time.</summary>
    Task<IReadOnlyList<RecordedEvent<TEvent>>> ReadAsync<TEvent>(EventQuery? query = null, CancellationToken cancellationToken = default)
        where TEvent : class, ISijilEvent;

    /// <summary>
    /// Reads and deserializes every event matching <paramref name="query"/>, ordered by time — for replaying a stream.
    /// Events of types this version doesn't know (written by a newer version on another device) are skipped.
    /// </summary>
    Task<IReadOnlyList<RecordedEvent<ISijilEvent>>> ReadEventsAsync(EventQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Merges envelopes written on other devices. Idempotent: envelopes already present are skipped.
    /// </summary>
    /// <returns>The number of envelopes that were new.</returns>
    Task<int> ImportAsync(IEnumerable<EventEnvelope> envelopes, CancellationToken cancellationToken = default);
}
