namespace Sijil.Core.Abstractions;

/// <summary>
/// Identifies the device writing events, so logs from the phone and the laptop can be merged during sync.
/// </summary>
public interface IDeviceIdentity
{
    /// <summary>A stable, unique id for this installation.</summary>
    string DeviceId { get; }
}
