using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Core.DependencyInjection;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Calculation;
using Sijil.Prayer.Options;
using Sijil.Prayer.Reminders;
using Sijil.Prayer.Services;

namespace Sijil.Prayer.DependencyInjection;

/// <summary>
/// Extension methods to add the prayer module.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds prayer times, the reminder planner and <see cref="IPrayerService"/>.
    /// The app should register its own <see cref="IReminderScheduler"/> to show notifications.
    /// </summary>
    public static IServiceCollection AddSijilPrayer(
        this IServiceCollection services,
        Action<PrayerOptions>? configure = null)
    {
        services.AddOptions<PrayerOptions>()
            .Configure(configure ?? (_ => { }))
            .Validate(o => o.Location.IsValid, "The prayer location is not valid.")
            .Validate(o => o.GentleReminderAfter > TimeSpan.Zero && o.FinalReminderBefore > TimeSpan.Zero,
                "Reminder offsets must be positive.");

        services.AddSijilEvents(typeof(ServiceCollectionExtensions).Assembly);

        services.TryAddSingleton<IPrayerTimesProvider, AstronomicalPrayerTimesProvider>();
        services.TryAddSingleton<IReminderPlanner, ReminderPlanner>();
        services.TryAddSingleton<IReminderScheduler, NoOpReminderScheduler>();
        services.TryAddSingleton<IPrayerService, PrayerService>();
        services.TryAddSingleton<ISunnahService, SunnahService>();

        return services;
    }
}
