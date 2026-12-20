using Sijil.Core.Abstractions;
using Sijil.Prayer.Abstractions;
using Sijil.Sync.GoogleDrive;
using Sijil.Sync.Services;

namespace Sijil.App.Services;

/// <summary>
/// What happens when the app comes to the foreground and while it stays open:
/// reminders for today and tomorrow are rescheduled (so they fire even if the app isn't opened tomorrow),
/// and sync runs now and every few minutes.
/// </summary>
public sealed class AppLifecycle(
    IPrayerService prayers,
    SyncCoordinator sync,
    IGoogleAuth googleAuth,
    ReminderNotifier reminderNotifier,
    IDateTimeProvider dateTimeProvider) : IDisposable
{
    public static readonly TimeSpan SyncInterval = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _initialized = new(1, 1);
    private PeriodicTimer? _timer;
    private bool _ready;
    private DateTimeOffset? _lastForeground;

    public event Action? SyncCompleted;

    public SyncCoordinatorReport? LastSync { get; private set; }

    public DateTimeOffset? LastSyncAt { get; private set; }

    public async Task OnForegroundAsync()
    {
        await EnsureInitializedAsync();

        if (_timer is null)
        {
            _timer = new PeriodicTimer(SyncInterval);
            _ = LoopAsync(_timer);
        }

        // On desktop, focus changes fire this often; once a minute is plenty.
        var now = dateTimeProvider.Now;
        if (_lastForeground is { } last && now - last < TimeSpan.FromMinutes(1))
            return;

        _lastForeground = now;

        var today = dateTimeProvider.Today;
        await prayers.RefreshRemindersAsync(today);
        await prayers.RefreshRemindersAsync(today.AddDays(1));
        await reminderNotifier.RefreshAsync();

        await SyncNowAsync();
    }

    public void OnBackground()
    {
        _timer?.Dispose();
        _timer = null;
        _ = SyncNowAsync();
    }

    public async Task<SyncCoordinatorReport> SyncNowAsync()
    {
        await EnsureInitializedAsync();

        var report = await sync.RunAsync();
        if (!report.WasSkipped || report.Error is not null)
        {
            LastSync = report;
            LastSyncAt = dateTimeProvider.Now;
        }

        SyncCompleted?.Invoke();
        return report;
    }

    private async Task LoopAsync(PeriodicTimer timer)
    {
        try
        {
            while (await timer.WaitForNextTickAsync())
                await SyncNowAsync();
        }
        catch (ObjectDisposedException)
        {
            // The app went to the background.
        }
    }

    private async Task EnsureInitializedAsync()
    {
        if (_ready)
            return;

        await _initialized.WaitAsync();
        try
        {
            if (!_ready)
            {
                await googleAuth.InitializeAsync();
                _ready = true;
            }
        }
        finally
        {
            _initialized.Release();
        }
    }

    public void Dispose() => _timer?.Dispose();
}
