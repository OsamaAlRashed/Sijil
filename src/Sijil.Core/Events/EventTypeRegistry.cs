using System.Reflection;
using Sijil.Core.Exceptions;

namespace Sijil.Core.Events;

/// <summary>
/// Maps event names in the log to CLR types and back.
/// </summary>
/// <remarks>
/// Populated once at startup by the modules, then only read. Not meant to be modified concurrently.
/// </remarks>
public sealed class EventTypeRegistry
{
    private readonly Dictionary<string, EventRegistration> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, EventRegistration> _byType = [];

    public IReadOnlyCollection<EventRegistration> Registrations => _byType.Values;

    public EventTypeRegistry Register<TEvent>()
        where TEvent : class, ISijilEvent
        => Register(typeof(TEvent));

    public EventTypeRegistry Register(Type type)
    {
        if (_byType.ContainsKey(type))
            return this;

        if (!typeof(ISijilEvent).IsAssignableFrom(type) || type.IsAbstract)
            throw new InvalidEventTypeException($"{type.Name} must be a concrete type implementing {nameof(ISijilEvent)}.");

        var attribute = type.GetCustomAttribute<SijilEventAttribute>()
            ?? throw new InvalidEventTypeException($"{type.Name} is missing [{nameof(SijilEventAttribute)}].");

        var registration = new EventRegistration(attribute.Name, attribute.Version, GetStream(attribute.Name, type), type);

        if (_byName.TryGetValue(registration.Name, out var existing))
            throw new InvalidEventTypeException(
                $"Event name '{registration.Name}' is used by both {existing.Type.Name} and {type.Name}.");

        _byName.Add(registration.Name, registration);
        _byType.Add(type, registration);

        return this;
    }

    /// <summary>Registers every event type declared in <paramref name="assembly"/>.</summary>
    public EventTypeRegistry RegisterFromAssembly(Assembly assembly)
    {
        var eventTypes = assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.GetCustomAttribute<SijilEventAttribute>() is not null);

        foreach (var type in eventTypes)
            Register(type);

        return this;
    }

    public EventRegistration Get(Type type)
        => _byType.TryGetValue(type, out var registration)
            ? registration
            : throw new InvalidEventTypeException($"{type.Name} is not registered. Did the module call AddSijilEvents?");

    public EventRegistration Get<TEvent>()
        where TEvent : class, ISijilEvent
        => Get(typeof(TEvent));

    public bool TryGet(string name, out EventRegistration registration)
        => _byName.TryGetValue(name, out registration!);

    private static string GetStream(string name, Type type)
    {
        var dot = name.IndexOf('.');

        if (dot <= 0 || dot == name.Length - 1)
            throw new InvalidEventTypeException($"Event name '{name}' on {type.Name} must look like 'stream.action'.");

        return name[..dot];
    }
}

/// <summary>
/// How one event type is known in the log.
/// </summary>
public sealed record EventRegistration(string Name, int Version, string Stream, Type Type);
