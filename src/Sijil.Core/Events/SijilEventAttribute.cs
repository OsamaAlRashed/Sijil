namespace Sijil.Core.Events;

/// <summary>
/// Gives an event its stable, serialized name, in the form <c>stream.action</c> (for example <c>prayer.marked</c>).
/// The part before the dot is the stream, which is usually the module.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SijilEventAttribute(string name, int version = 1) : Attribute
{
    public string Name { get; } = name;

    public int Version { get; } = version;
}
