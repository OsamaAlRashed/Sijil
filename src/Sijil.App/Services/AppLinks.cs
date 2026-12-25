namespace Sijil.App.Services;

/// <summary>
/// Pages opened from outside the app (the Home Screen widget). The platform hands a route here, maybe before Blazor
/// has started; the layout takes it on its first render, or straight away through <see cref="Requested"/>.
/// </summary>
public static class AppLinks
{
    public const string RouteExtra = "sijil.route";

    private static string? s_pending;

    public static event Action? Requested;

    /// <summary>The command bar, optionally with a word already typed ("مهمة", "ذكرني").</summary>
    public static string Command(string? prefix = null)
        => prefix is null ? "command" : $"command?prefix={Uri.EscapeDataString(prefix)}";

    /// <summary>The command bar, listening straight away (the widget's microphone).</summary>
    public static string Voice() => "command?voice=1";

    public static void Request(string route)
    {
        s_pending = route;
        Requested?.Invoke();
    }

    public static string? TakePending() => Interlocked.Exchange(ref s_pending, null);
}
