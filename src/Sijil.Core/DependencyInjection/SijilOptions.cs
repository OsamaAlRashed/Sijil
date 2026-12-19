using System.Reflection;

namespace Sijil.Core.DependencyInjection;

/// <summary>
/// App-wide settings for Sijil's core.
/// </summary>
public sealed class SijilOptions
{
    /// <summary>
    /// A stable id for this installation. The app generates it on first run and keeps it in preferences.
    /// </summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>The user's time zone. Defaults to the device's.</summary>
    public TimeZoneInfo? TimeZone { get; set; }
}

/// <summary>
/// The assemblies whose events are registered in the log. Filled by each module's AddSijil… call.
/// </summary>
public sealed class EventRegistryOptions
{
    public List<Assembly> Assemblies { get; } = [];
}
