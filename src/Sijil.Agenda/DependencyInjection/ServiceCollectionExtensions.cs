using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Agenda.Abstractions;
using Sijil.Agenda.Services;
using Sijil.Agenda.Tasks;
using Sijil.Core.DependencyInjection;

namespace Sijil.Agenda.DependencyInjection;

/// <summary>
/// Extension methods to add the agenda module (appointments and tasks). Requires the prayer module.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSijilAgenda(this IServiceCollection services)
    {
        services.AddSijilEvents(typeof(ServiceCollectionExtensions).Assembly);
        services.TryAddSingleton<IAgendaService, AgendaService>();
        services.TryAddSingleton<ITaskService, TaskService>();

        return services;
    }
}
