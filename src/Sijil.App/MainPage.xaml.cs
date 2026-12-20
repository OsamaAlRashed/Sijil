namespace Sijil.App;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();

#if ANDROID
        // Recitation plays ayah after ayah: the next one starts when the last ends, with no tap in between.
        blazorWebView.BlazorWebViewInitialized += (_, e) => e.WebView.Settings.MediaPlaybackRequiresUserGesture = false;
#endif
    }
}
