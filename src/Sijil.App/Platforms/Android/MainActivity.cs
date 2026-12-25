using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Sijil.App.Droid;
using Sijil.App.Services;

namespace Sijil.App;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
                           | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        OpenRequestedRoute(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenRequestedRoute(intent);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        PlayServicesGoogleAuth.OnActivityResult(requestCode, resultCode, data);
        AndroidVoiceInput.OnActivityResult(requestCode, resultCode, data);
    }

    /// <summary>A widget tap carries the page to open (the command bar). Taken once, so rotating doesn't reopen it.</summary>
    private static void OpenRequestedRoute(Intent? intent)
    {
        if (intent?.GetStringExtra(AppLinks.RouteExtra) is { Length: > 0 } route)
        {
            intent.RemoveExtra(AppLinks.RouteExtra);
            AppLinks.Request(route);
        }
    }
}
