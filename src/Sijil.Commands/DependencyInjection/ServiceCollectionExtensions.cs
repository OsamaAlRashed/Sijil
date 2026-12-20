using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Commands.Abstractions;
using Sijil.Commands.Services;
using Sijil.Core.DependencyInjection;

namespace Sijil.Commands.DependencyInjection;

/// <summary>
/// Extension methods to add the command bar. Requires the agenda, notes, quran and prayer modules.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSijilCommands(this IServiceCollection services)
    {
        services.TryAddSingleton<ICommandService, CommandService>();
        services.TryAddSingleton<IClaudeQueue, ClaudeQueue>();
        services.AddSijilEvents(typeof(ServiceCollectionExtensions).Assembly);
        return services;
    }
}
