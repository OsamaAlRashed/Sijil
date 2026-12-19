namespace Sijil.Prayer.Models;

/// <summary>
/// Where the user is. Prayer times depend on it.
/// </summary>
public sealed record GeoLocation(double Latitude, double Longitude, string Name)
{
    public static GeoLocation Dubai { get; } = new(25.2048, 55.2708, "دبي");

    public bool IsValid
        => Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
}
