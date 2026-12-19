namespace Sijil.Core.Events;

/// <summary>
/// Filters for reading the log. Every filter left null matches everything.
/// </summary>
public sealed record EventQuery
{
    public static EventQuery All { get; } = new();

    public string? Stream { get; init; }

    public string? Type { get; init; }

    /// <summary>Inclusive lower bound.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Exclusive upper bound.</summary>
    public DateTimeOffset? To { get; init; }

    public string? DeviceId { get; init; }

    public static EventQuery ForStream(string stream)
        => new() { Stream = stream };

    /// <summary>All events recorded on <paramref name="date"/> in the time zone of <paramref name="offset"/>.</summary>
    public static EventQuery ForDay(DateOnly date, TimeSpan offset)
    {
        var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), offset);
        return new() { From = start, To = start.AddDays(1) };
    }

    public bool Matches(EventEnvelope envelope)
        => (Stream is null || envelope.Stream == Stream)
        && (Type is null || envelope.Type == Type)
        && (From is null || envelope.OccurredAt >= From)
        && (To is null || envelope.OccurredAt < To)
        && (DeviceId is null || envelope.DeviceId == DeviceId);
}
