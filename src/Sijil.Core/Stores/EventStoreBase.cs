using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;
using Sijil.Core.Serialization;

namespace Sijil.Core.Stores;

/// <summary>
/// Everything an event store does that doesn't depend on where events are kept:
/// building envelopes, serializing, filtering by type, and notifying listeners.
/// A storage only implements the three persistence methods.
/// </summary>
public abstract class EventStoreBase : IEventStore
{
    private readonly EventTypeRegistry _registry;
    private readonly IEventSerializer _serializer;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IDeviceIdentity _device;

    protected EventStoreBase(
        EventTypeRegistry registry,
        IEventSerializer serializer,
        IDateTimeProvider dateTimeProvider,
        IDeviceIdentity device)
    {
        _registry = registry;
        _serializer = serializer;
        _dateTimeProvider = dateTimeProvider;
        _device = device;
    }

    /// <inheritdoc/>
    public event EventHandler<EventEnvelope>? EventRecorded;

    #region Persistence

    /// <summary>Persists a single new envelope.</summary>
    protected abstract Task SaveAsync(EventEnvelope envelope, CancellationToken cancellationToken);

    /// <summary>Returns the envelopes matching <paramref name="query"/>, ordered by time, then by the order they were stored.</summary>
    protected abstract Task<IReadOnlyList<EventEnvelope>> QueryAsync(EventQuery query, CancellationToken cancellationToken);

    /// <summary>Persists the envelopes whose id is not stored yet, and returns those.</summary>
    protected abstract Task<IReadOnlyList<EventEnvelope>> SaveMissingAsync(
        IReadOnlyList<EventEnvelope> envelopes,
        CancellationToken cancellationToken);

    #endregion

    #region Store

    /// <inheritdoc/>
    public virtual async Task<SijilResult<EventEnvelope>> AppendAsync<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : class, ISijilEvent
    {
        ArgumentNullException.ThrowIfNull(@event);

        var registration = _registry.Get<TEvent>();
        var now = _dateTimeProvider.Now;

        var envelope = new EventEnvelope(
            Id: Guid.CreateVersion7(now),
            Type: registration.Name,
            Version: registration.Version,
            Stream: registration.Stream,
            OccurredAt: now,
            DeviceId: _device.DeviceId,
            Payload: _serializer.Serialize(@event, registration.Type));

        try
        {
            await SaveAsync(envelope, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return SijilResult.Failed<EventEnvelope>(exception);
        }

        EventRecorded?.Invoke(this, envelope);

        return envelope;
    }

    /// <inheritdoc/>
    public virtual Task<IReadOnlyList<EventEnvelope>> ReadAsync(
        EventQuery query,
        CancellationToken cancellationToken = default)
        => QueryAsync(query, cancellationToken);

    /// <inheritdoc/>
    public virtual async Task<IReadOnlyList<RecordedEvent<TEvent>>> ReadAsync<TEvent>(
        EventQuery? query = null,
        CancellationToken cancellationToken = default)
        where TEvent : class, ISijilEvent
    {
        var registration = _registry.Get<TEvent>();

        var envelopes = await QueryAsync(
            (query ?? EventQuery.All) with { Type = registration.Name },
            cancellationToken);

        return envelopes
            .Select(e => new RecordedEvent<TEvent>(e, (TEvent)_serializer.Deserialize(e.Payload, registration.Type)))
            .ToList();
    }

    /// <inheritdoc/>
    public virtual async Task<IReadOnlyList<RecordedEvent<ISijilEvent>>> ReadEventsAsync(
        EventQuery query,
        CancellationToken cancellationToken = default)
    {
        var envelopes = await QueryAsync(query, cancellationToken);
        var result = new List<RecordedEvent<ISijilEvent>>(envelopes.Count);

        foreach (var envelope in envelopes)
        {
            if (_registry.TryGet(envelope.Type, out var registration))
                result.Add(new(envelope, _serializer.Deserialize(envelope.Payload, registration.Type)));
        }

        return result;
    }

    /// <inheritdoc/>
    public virtual async Task<int> ImportAsync(
        IEnumerable<EventEnvelope> envelopes,
        CancellationToken cancellationToken = default)
    {
        // OrderBy is stable, so events from the same instant keep the order the other device wrote them in.
        var distinct = envelopes
            .DistinctBy(e => e.Id)
            .OrderBy(e => e.OccurredAt)
            .ToList();

        if (distinct.Count == 0)
            return 0;

        var saved = await SaveMissingAsync(distinct, cancellationToken);

        foreach (var envelope in saved)
            EventRecorded?.Invoke(this, envelope);

        return saved.Count;
    }

    #endregion
}
