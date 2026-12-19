using Sijil.Core.Abstractions;

namespace Sijil.Core.Providers;

/// <inheritdoc/>
public sealed class DateTimeProvider(TimeZoneInfo? timeZone = null) : IDateTimeProvider
{
    /// <inheritdoc/>
    public TimeZoneInfo TimeZone { get; } = timeZone ?? TimeZoneInfo.Local;

    /// <inheritdoc/>
    public DateTimeOffset Now => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZone);
}
