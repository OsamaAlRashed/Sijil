using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Providers;
using Sijil.Core.Serialization;
using Sijil.Core.Stores;

namespace Sijil.Core.DependencyInjection;

/// <summary>
/// Extension methods to add Sijil's core services.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds the core services: time, device identity, the event type registry and the serializer.
    /// A store must be added separately (<see cref="AddSijilInMemoryStore"/> or the SQLite one).
    /// </summary>
    public static IServiceCollection AddSijilCore(
        this IServiceCollection services,
        Action<SijilOptions>? configure = null)
    {
        services.AddOptions<SijilOptions>()
            .Configure(configure ?? (_ => { }))
            .Validate(o => !string.IsNullOrWhiteSpace(o.DeviceId), $"{nameof(SijilOptions.DeviceId)} is required.")
            .ValidateOnStart();

        services.TryAddSingleton<IDateTimeProvider>(sp =>
            new DateTimeProvider(sp.GetRequiredService<IOptions<SijilOptions>>().Value.TimeZone));

        services.TryAddSingleton<IDeviceIdentity>(sp =>
            new DeviceIdentity(sp.GetRequiredService<IOptions<SijilOptions>>().Value.DeviceId));

        services.TryAddSingleton<IEventSerializer, JsonEventSerializer>();

        services.TryAddSingleton(sp =>
        {
            var registry = new EventTypeRegistry();

            foreach (var assembly in sp.GetRequiredService<IOptions<EventRegistryOptions>>().Value.Assemblies.Distinct())
                registry.RegisterFromAssembly(assembly);

            return registry;
        });

        return services;
    }

    /// <summary>
    /// Registers every event declared in <paramref name="assembly"/>. Each module calls this for itself.
    /// </summary>
    public static IServiceCollection AddSijilEvents(this IServiceCollection services, Assembly assembly)
    {
        services.Configure<EventRegistryOptions>(o => o.Assemblies.Add(assembly));
        return services;
    }

    /// <summary>
    /// Uses an in-memory log. For tests and previews only: nothing survives a restart.
    /// </summary>
    public static IServiceCollection AddSijilInMemoryStore(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<IEventStore, InMemoryEventStore>());
        return services;
    }
}
