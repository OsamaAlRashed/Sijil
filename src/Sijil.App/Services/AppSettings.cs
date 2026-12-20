using Microsoft.Extensions.Options;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;
using Sijil.Prayer.Options;
using Sijil.Sync.GoogleDrive;
using Sijil.Sync.Options;

namespace Sijil.App.Services;

public enum SyncMode
{
    None = 0,
    GoogleDrive = 1,
    Folder = 2,
}

/// <summary>
/// Where the app keeps simple settings (platform preferences in the app; a dictionary in tests).
/// </summary>
public interface IKeyValueStore
{
    string Get(string key, string fallback);

    void Set(string key, string value);
}

/// <summary>
/// Every user setting, in one place. Saving updates the live options the modules read,
/// so a change in Settings applies at once, without restarting.
/// </summary>
public sealed class AppSettings(
    IKeyValueStore store,
    IOptionsMonitorCache<PrayerOptions> prayerCache,
    IOptionsMonitorCache<SyncOptions> syncCache,
    IOptionsMonitorCache<GoogleDriveOptions> driveCache)
{
    public event Action? Changed;

    #region Values

    public bool OnboardingDone
    {
        get => Bool("onboarding.done", false);
        set => Set("onboarding.done", value);
    }

    public string DeviceId => GetOrCreateDeviceId(store);

    public string LocationName { get => store.Get("prayer.location.name", GeoLocation.Dubai.Name); set => store.Set("prayer.location.name", value); }

    public double Latitude { get => Double("prayer.location.lat", GeoLocation.Dubai.Latitude); set => Set("prayer.location.lat", value); }

    public double Longitude { get => Double("prayer.location.lon", GeoLocation.Dubai.Longitude); set => Set("prayer.location.lon", value); }

    public CalculationMethod Method { get => Enum("prayer.method", CalculationMethod.Dubai); set => Set("prayer.method", value); }

    public AsrMethod Asr { get => Enum("prayer.asr", AsrMethod.Standard); set => Set("prayer.asr", value); }

    public ReminderStyle ReminderStyle { get => Enum("prayer.style", ReminderStyle.Balanced); set => Set("prayer.style", value); }

    public int GentleReminderMinutes { get => Int("prayer.gentle", 25); set => Set("prayer.gentle", value); }

    public int FinalReminderMinutes { get => Int("prayer.final", 40); set => Set("prayer.final", value); }

    public SyncMode SyncMode { get => Enum("sync.mode", SyncMode.None); set => Set("sync.mode", value); }

    public string SyncFolder { get => store.Get("sync.folder", string.Empty); set => store.Set("sync.folder", value.Trim()); }

    public string GoogleClientId { get => store.Get("google.client_id", string.Empty) is { Length: > 0 } id ? id : BuiltIn("SijilGoogleClientId"); set => store.Set("google.client_id", value.Trim()); }

    public string GoogleClientSecret { get => store.Get("google.client_secret", string.Empty) is { Length: > 0 } secret ? secret : BuiltIn("SijilGoogleClientSecret"); set => store.Set("google.client_secret", value.Trim()); }

    public bool ClaudeSummary { get => Bool("claude.summary", true); set => Set("claude.summary", value); }

    public bool ClaudeSummaryAgenda { get => Bool("claude.agenda", true); set => Set("claude.agenda", value); }

    public bool ClaudeSummaryPrayer { get => Bool("claude.prayer", true); set => Set("claude.prayer", value); }

    public bool ClaudeSummaryNotes { get => Bool("claude.notes", true); set => Set("claude.notes", value); }

    public bool ClaudeInbox { get => Bool("claude.inbox", false); set => Set("claude.inbox", value); }

    /// <summary>The reciter for listening to an ayah (see <see cref="QuranReciters"/>).</summary>
    public string QuranReciter { get => store.Get("quran.reciter", QuranReciters.Default.Id); set => store.Set("quran.reciter", value); }

    /// <summary>"light", "dark", or empty to follow the system.</summary>
    public string Theme { get => store.Get("ui.theme", string.Empty); set => store.Set("ui.theme", value); }

    /// <summary>Whether the Quran opens as a full mushaf page or ayah by ayah with tafsir.</summary>
    public bool QuranPageMode { get => Bool("quran.pageMode", false); set => Set("quran.pageMode", value); }

    #endregion

    /// <summary>Applies the saved values to the modules' options. Call after changing settings.</summary>
    /// <summary>
    /// True when the build carries a Google client (desktop builds made with SijilGoogleClientId), so nobody types one.
    /// A desktop client's secret isn't confidential: Google documents installed-app secrets as safe to ship.
    /// </summary>
    public static bool HasBuiltInGoogleClient => BuiltIn("SijilGoogleClientId").Length > 0;

    private static string BuiltIn(string key)
        => typeof(AppSettings).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .OfType<System.Reflection.AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == key)?.Value ?? string.Empty;

    public void Apply()
    {
        prayerCache.TryRemove(Options.DefaultName);
        syncCache.TryRemove(Options.DefaultName);
        driveCache.TryRemove(Options.DefaultName);
        Changed?.Invoke();
    }

    public void ConfigurePrayer(PrayerOptions o)
    {
        o.Location = new GeoLocation(Latitude, Longitude, LocationName);
        o.Method = Method;
        o.Asr = Asr;
        o.ReminderStyle = ReminderStyle;
        o.GentleReminderAfter = TimeSpan.FromMinutes(Math.Clamp(GentleReminderMinutes, 5, 90));
        o.FinalReminderBefore = TimeSpan.FromMinutes(Math.Clamp(FinalReminderMinutes, 10, 120));
    }

    public void ConfigureSync(SyncOptions o)
    {
        o.WriteClaudeSummary = ClaudeSummary;
        o.SummaryIncludesAgenda = ClaudeSummaryAgenda;
        o.SummaryIncludesPrayerAndWird = ClaudeSummaryPrayer;
        o.SummaryIncludesPinnedNotes = ClaudeSummaryNotes;
        o.ImportClaudeInbox = ClaudeInbox;
    }

    public void ConfigureDrive(GoogleDriveOptions o)
    {
        o.ClientId = GoogleClientId;
        o.ClientSecret = GoogleClientSecret;
    }

    /// <summary>
    /// A stable id for this installation, made on first run (e.g. <c>android-3f9c2a1b</c>).
    /// It names this device's files in the sync folder.
    /// </summary>
    public static string GetOrCreateDeviceId(IKeyValueStore store)
    {
        var id = store.Get("device.id", string.Empty);
        if (id.Length > 0)
            return id;

        var name = DeviceName();
        id = $"{name}-{Guid.NewGuid():N}"[..(name.Length + 9)];
        store.Set("device.id", id);
        return id;
    }

    /// <summary>Common places, so the user doesn't need location permission to start.</summary>
    public static IReadOnlyList<GeoLocation> Cities { get; } =
    [
        GeoLocation.Dubai,
        new(24.4539, 54.3773, "أبوظبي"),
        new(25.3463, 55.4209, "الشارقة"),
        new(25.4052, 55.5136, "عجمان"),
        new(33.5138, 36.2765, "دمشق"),
        new(36.2021, 37.1343, "حلب"),
        new(34.7324, 36.7137, "حمص"),
        new(21.3891, 39.8579, "مكة"),
        new(24.7136, 46.6753, "الرياض"),
    ];

    private static string DeviceName()
        => OperatingSystem.IsAndroid() ? "android"
         : OperatingSystem.IsIOS() ? "iphone"
         : OperatingSystem.IsWindows() ? "windows"
         : OperatingSystem.IsMacCatalyst() || OperatingSystem.IsMacOS() ? "mac"
         : "device";

    #region Typed access

    private bool Bool(string key, bool fallback) => bool.TryParse(store.Get(key, ""), out var v) ? v : fallback;

    private int Int(string key, int fallback) => int.TryParse(store.Get(key, ""), out var v) ? v : fallback;

    private double Double(string key, double fallback)
        => double.TryParse(store.Get(key, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private T Enum<T>(string key, T fallback) where T : struct, Enum
        => System.Enum.TryParse<T>(store.Get(key, ""), out var v) ? v : fallback;

    private void Set<T>(string key, T value)
        => store.Set(key, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);

    #endregion
}
