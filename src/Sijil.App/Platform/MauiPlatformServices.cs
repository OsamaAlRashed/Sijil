using Sijil.App.Services;
using Sijil.Sync.GoogleDrive;

namespace Sijil.App.Platform;

/// <summary>Settings in the platform's preferences.</summary>
internal sealed class MauiKeyValueStore : IKeyValueStore
{
    public string Get(string key, string fallback) => Preferences.Default.Get(key, fallback);

    public void Set(string key, string value) => Preferences.Default.Set(key, value);
}

/// <summary>Tokens in Keychain (Apple), Keystore (Android) or DPAPI (Windows).</summary>
internal sealed class MauiSecureStore : ISecureStore
{
    public Task<string?> GetAsync(string key) => SecureStorage.Default.GetAsync(key);

    public Task SetAsync(string key, string value) => SecureStorage.Default.SetAsync(key, value);

    public void Remove(string key) => SecureStorage.Default.Remove(key);
}

internal sealed class MauiBrowserLauncher : IBrowserLauncher
{
    public Task OpenAsync(Uri uri)
        => MainThread.InvokeOnMainThreadAsync(() => Browser.Default.OpenAsync(uri, BrowserLaunchMode.External));
}

internal sealed class MauiClipboard : IClipboardService
{
    public Task SetTextAsync(string text)
        => MainThread.InvokeOnMainThreadAsync(() => Clipboard.Default.SetTextAsync(text));
}

internal sealed class MauiLocationService : ILocationService
{
    public async Task<(double Latitude, double Longitude)?> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var status = await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.LocationWhenInUse>);
            if (status != PermissionStatus.Granted)
                return null;

            var location = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.Low, TimeSpan.FromSeconds(15)), cancellationToken);

            return location is null ? null : (location.Latitude, location.Longitude);
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
        {
            return null;
        }
    }
}

internal sealed class MauiAppVersion : IAppVersion
{
    public int Build => int.TryParse(AppInfo.Current.BuildString, out var build) ? build : 0;

    public string Display => AppInfo.Current.VersionString;
}
