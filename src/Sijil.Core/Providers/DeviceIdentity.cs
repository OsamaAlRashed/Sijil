using Sijil.Core.Abstractions;

namespace Sijil.Core.Providers;

/// <inheritdoc/>
public sealed class DeviceIdentity : IDeviceIdentity
{
    public DeviceIdentity(string deviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        DeviceId = deviceId;
    }

    /// <inheritdoc/>
    public string DeviceId { get; }
}
