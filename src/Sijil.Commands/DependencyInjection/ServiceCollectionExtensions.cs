using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Commands.Services;

namespace Sijil.Commands.DependencyInjection;

/// <summary>
/// Extension methods to add the command bar. Requires the agenda, notes, quran and prayer modules.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSijilCommands(this IServiceCollection services)
    {
        services.TryAddSingleton<ICommandService, CommandService>();
        return services;
    }
}
