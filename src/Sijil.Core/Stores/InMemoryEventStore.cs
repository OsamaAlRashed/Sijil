using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Serialization;

namespace Sijil.Core.Stores;

/// <summary>
/// Keeps the log in memory. Used by tests and previews; the app uses the SQLite store.
/// </summary>
public sealed class InMemoryEventStore(
    EventTypeRegistry registry,
    IEventSerializer serializer,
    IDateTimeProvider dateTimeProvider,
    IDeviceIdentity device)
    : EventStoreBase(registry, serializer, dateTimeProvider, device)
{
    private readonly List<EventEnvelope> _envelopes = [];
    private readonly HashSet<Guid> _ids = [];
    private readonly Lock _lock = new();

    /// <inheritdoc/>
    protected override Task SaveAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_ids.Add(envelope.Id))
                _envelopes.Add(envelope);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override Task<IReadOnlyList<EventEnvelope>> QueryAsync(EventQuery query, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            IReadOnlyList<EventEnvelope> result = _envelopes
                .Where(query.Matches)
                .OrderBy(e => e.OccurredAt) // stable: same-instant events keep the order they were recorded in
                .ToList();

            return Task.FromResult(result);
        }
    }

    /// <inheritdoc/>
    protected override Task<IReadOnlyList<EventEnvelope>> SaveMissingAsync(
        IReadOnlyList<EventEnvelope> envelopes,
        CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            IReadOnlyList<EventEnvelope> saved = envelopes.Where(e => _ids.Add(e.Id)).ToList();
            _envelopes.AddRange(saved);

            return Task.FromResult(saved);
        }
    }
}
