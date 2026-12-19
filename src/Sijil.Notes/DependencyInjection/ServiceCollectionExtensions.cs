using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Core.DependencyInjection;
using Sijil.Notes.Abstractions;
using Sijil.Notes.Services;

namespace Sijil.Notes.DependencyInjection;

/// <summary>
/// Extension methods to add the notes module.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSijilNotes(this IServiceCollection services)
    {
        services.AddSijilEvents(typeof(ServiceCollectionExtensions).Assembly);
        services.TryAddSingleton<INotesService, NotesService>();

        return services;
    }
}
