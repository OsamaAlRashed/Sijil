using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sijil.Agenda.DependencyInjection;
using Sijil.App.Platform;
using Sijil.App.Services;
using Sijil.Commands.DependencyInjection;
using Sijil.Core.DependencyInjection;
using Sijil.Notes.DependencyInjection;
using Sijil.Prayer.DependencyInjection;
using Sijil.Prayer.Options;
using Sijil.Quran.Abstractions;
using Sijil.Quran.Data;
using Sijil.Quran.DependencyInjection;
using Sijil.Reports.DependencyInjection;
using Sijil.Storage.Sqlite;
using Sijil.Sync.DependencyInjection;
using Sijil.Sync.GoogleDrive;
using Sijil.Sync.Options;
using Sijil.Vault.DependencyInjection;

#if ANDROID || IOS
using Plugin.LocalNotification;
using Sijil.Prayer.Abstractions;
#endif

namespace Sijil.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder.UseMauiApp<SijilApp>();
        builder.Services.AddMauiBlazorWebView();

#if ANDROID || IOS
        builder.UseLocalNotification(LocalNotifications.Configure);
#endif

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        var dataFolder = FileSystem.AppDataDirectory;
        var vaultFile = Path.Combine(dataFolder, "vault.sijil");
        var keyValues = new MauiKeyValueStore();

        // Platform services
        builder.Services
            .AddSingleton<IKeyValueStore>(keyValues)
            .AddSingleton<AppSettings>()
            .AddSingleton<ISecureStore, MauiSecureStore>()
            .AddSingleton<IBrowserLauncher, MauiBrowserLauncher>()
            .AddSingleton<IClipboardService, MauiClipboard>()
#if ANDROID
            .AddSingleton<IVoiceInput, Sijil.App.Droid.AndroidVoiceInput>()
#else
            .AddSingleton<IVoiceInput, NoVoiceInput>()
#endif
            .AddSingleton<ILocationService, MauiLocationService>()
            .AddSingleton<LocalNotifications>()
            .AddSingleton<IAppNotifications>(sp => sp.GetRequiredService<LocalNotifications>())
            .AddSingleton<IAppVersion, MauiAppVersion>()
            .AddSingleton<UpdateChecker>()
            .AddSingleton<ReminderNotifier>()
            .AddSingleton<AppLifecycle>();

#if ANDROID
        // Native Google sign-in. Registered before AddSijilGoogleDrive, which only adds the browser flow if nothing is here.
        builder.Services.AddSingleton<IGoogleAuth, Sijil.App.Droid.PlayServicesGoogleAuth>();
#endif

#if ANDROID || IOS
        builder.Services.AddSingleton<IReminderScheduler>(sp => sp.GetRequiredService<LocalNotifications>());
#endif

        // Settings flow into the modules' options, and are re-read after every save.
        builder.Services
            .AddSingleton<IConfigureOptions<PrayerOptions>>(sp => new ConfigureOptions<PrayerOptions>(sp.GetRequiredService<AppSettings>().ConfigurePrayer))
            .AddSingleton<IConfigureOptions<SyncOptions>>(sp => new ConfigureOptions<SyncOptions>(o =>
            {
                sp.GetRequiredService<AppSettings>().ConfigureSync(o);
                o.BackupFiles["vault.sijil"] = vaultFile;
            }))
            .AddSingleton<IConfigureOptions<GoogleDriveOptions>>(sp => new ConfigureOptions<GoogleDriveOptions>(sp.GetRequiredService<AppSettings>().ConfigureDrive));

        // Sijil
        builder.Services
            .AddSijilCore(o => o.DeviceId = AppSettings.GetOrCreateDeviceId(keyValues))
            .AddSijilSqliteStore(Path.Combine(dataFolder, "sijil.db"))
            .AddSijilPrayer()
            .AddSijilQuran()
            .AddSijilAgenda()
            .AddSijilNotes()
            .AddSijilReports()
            .AddSijilCommands()
            .AddSijilVault(vaultFile)
            .AddSijilGoogleDrive()
            .AddSijilSync<SyncTargetSelector>();

        builder.Services.AddSingleton<IQuranTextSource>(
            new BundledQuranTextSource(() => FileSystem.OpenAppPackageFileAsync("quran.json.gz")));

        var app = builder.Build();

#if ANDROID || IOS
        LocalNotifications.HandleActions(app.Services);
#endif

        return app;
    }
}
