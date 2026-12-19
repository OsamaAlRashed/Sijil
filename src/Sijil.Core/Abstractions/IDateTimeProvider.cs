namespace Sijil.Core.Abstractions;

/// <summary>
/// Provides the current time in the user's time zone.
/// Every time-dependent piece of Sijil asks this instead of <see cref="DateTimeOffset.Now"/>, so tests control time.
/// </summary>
public interface IDateTimeProvider
{
    /// <summary>The current moment, expressed in <see cref="TimeZone"/>.</summary>
    DateTimeOffset Now { get; }

    /// <summary>The user's time zone (changes when travelling).</summary>
    TimeZoneInfo TimeZone { get; }

    /// <summary>Today's date in the user's time zone.</summary>
    DateOnly Today => DateOnly.FromDateTime(Now.DateTime);
}
