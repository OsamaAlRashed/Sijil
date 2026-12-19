using Sijil.App.Services;

namespace Sijil.App;

public partial class SijilApp : Application
{
    private readonly AppLifecycle _lifecycle;

    public SijilApp(AppLifecycle lifecycle)
    {
        InitializeComponent();
        _lifecycle = lifecycle;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new MainPage()) { Title = "سِجِل" };

        // Reschedule reminders and sync whenever the app comes back.
        window.Activated += (_, _) => _ = _lifecycle.OnForegroundAsync();
        window.Deactivated += (_, _) => _lifecycle.OnBackground();

        return window;
    }
}
