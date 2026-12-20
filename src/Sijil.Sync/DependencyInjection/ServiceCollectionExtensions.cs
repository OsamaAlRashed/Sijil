using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Core.DependencyInjection;
using Sijil.Sync.Abstractions;
using Sijil.Sync.GoogleDrive;
using Sijil.Sync.Options;
using Sijil.Sync.Services;
using Sijil.Sync.Targets;

namespace Sijil.Sync.DependencyInjection;

/// <summary>
/// Extension methods to add sync.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Syncs through a local folder (e.g. inside Google Drive for desktop).</summary>
    public static IServiceCollection AddSijilFolderSync(
        this IServiceCollection services,
        string folder,
        Action<SyncOptions>? configure = null)
        => services.AddSijilSync(new FolderSyncTarget(folder), configure);

    /// <summary>Syncs through a given target instance.</summary>
    public static IServiceCollection AddSijilSync(
        this IServiceCollection services,
        ISyncTarget target,
        Action<SyncOptions>? configure = null)
    {
        services.TryAddSingleton(target);
        return services.AddSyncServices(configure);
    }

    /// <summary>Syncs through a target resolved from the container (e.g. one that switches between Drive and a folder).</summary>
    public static IServiceCollection AddSijilSync<TTarget>(
        this IServiceCollection services,
        Action<SyncOptions>? configure = null)
        where TTarget : class, ISyncTarget
    {
        services.TryAddSingleton<ISyncTarget, TTarget>();
        return services.AddSyncServices(configure);
    }

    /// <summary>
    /// Adds Google sign-in and the Drive target. The app provides <see cref="ISecureStore"/> and <see cref="IBrowserLauncher"/>.
    /// </summary>
    public static IServiceCollection AddSijilGoogleDrive(
        this IServiceCollection services,
        Action<GoogleDriveOptions>? configure = null)
    {
        services.AddOptions<GoogleDriveOptions>().Configure(configure ?? (_ => { }));
        services.TryAddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(60) });
        services.TryAddSingleton<IGoogleAuth, GoogleAuth>();
        services.TryAddSingleton<GoogleDriveSyncTarget>();

        return services;
    }

    private static IServiceCollection AddSyncServices(this IServiceCollection services, Action<SyncOptions>? configure)
    {
        services.AddOptions<SyncOptions>().Configure(configure ?? (_ => { }));
        services.AddSijilEvents(typeof(ServiceCollectionExtensions).Assembly);
        services.TryAddSingleton<EventLogSync>();
        services.TryAddSingleton<BackupMirror>();
        services.TryAddSingleton<ClaudeBridge>();
        services.TryAddSingleton<SyncCoordinator>();

        return services;
    }
}
