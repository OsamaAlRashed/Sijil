using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Core.DependencyInjection;
using Sijil.Quran.Abstractions;
using Sijil.Quran.Services;

namespace Sijil.Quran.DependencyInjection;

/// <summary>
/// Extension methods to add the Quran module.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds the wird service. The app registers an <see cref="IQuranTextSource"/> over its bundled data.
    /// </summary>
    public static IServiceCollection AddSijilQuran(this IServiceCollection services)
    {
        services.AddSijilEvents(typeof(ServiceCollectionExtensions).Assembly);
        services.TryAddSingleton<IWirdService, WirdService>();

        return services;
    }
}
