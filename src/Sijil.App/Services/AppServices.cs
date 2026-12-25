using Sijil.Agenda.Models;
using Sijil.Agenda.Reminders;
using Sijil.Core.Abstractions;
using Sijil.Sync.Abstractions;
using Sijil.Sync.GoogleDrive;
using Sijil.Sync.Targets;

namespace Sijil.App.Services;

/// <summary>Copies text (for the vault). Implemented per platform.</summary>
public interface IClipboardService
{
    Task SetTextAsync(string text);

    /// <summary>
    /// The picture on the clipboard, read natively where the web view can't (Android). Null when there's none
    /// or the platform leaves it to the page (navigator.clipboard).
    /// </summary>
    Task<(string ContentType, byte[] Data)?> GetImageAsync();
}

/// <summary>The device's location, for prayer times. Implemented per platform.</summary>
public interface ILocationService
{
    Task<(double Latitude, double Longitude)?> GetCurrentAsync(CancellationToken cancellationToken = default);
}

/// <summary>Notification permission and appointment reminders. Implemented per platform.</summary>
public interface IAppNotifications
{
    bool IsSupported { get; }

    Task<bool> RequestPermissionAsync();

    Task ScheduleAppointmentAsync(Appointment appointment);

    Task CancelAppointmentAsync(Guid appointmentId);

    /// <summary>Replaces every scheduled repeating-reminder notification with <paramref name="occurrences"/>.</summary>
    Task ReplaceRemindersAsync(IReadOnlyList<ReminderOccurrence> occurrences);

    /// <summary>Takes one reminder notification off the screen (it was marked done in the app).</summary>
    void DismissReminder(ReminderOccurrence occurrence);
}

/// <summary>
/// Keeps the next week of repeating reminders scheduled as notifications, so they ring even when the app stays closed.
/// Called when the app comes forward and after any change on the reminders screen.
/// </summary>
public sealed class ReminderNotifier(IReminderService reminders, IAppNotifications notifications, IDateTimeProvider clock)
{
    private static readonly TimeSpan Ahead = TimeSpan.FromDays(7);
    private const int MaxScheduled = 60;

    public async Task RefreshAsync()
    {
        if (!notifications.IsSupported)
            return;

        var now = clock.Now;
        var upcoming = await reminders.GetUpcomingAsync(now, now + Ahead);
        await notifications.ReplaceRemindersAsync(upcoming.Take(MaxScheduled).ToList());
    }

    public async Task<bool> UnmarkDoneAsync(ReminderOccurrence occurrence)
    {
        var result = await reminders.UnmarkDoneAsync(occurrence.ReminderId, occurrence.Date, occurrence.Time);
        if (result.IsSucceeded)
            await RefreshAsync();

        return result.IsSucceeded;
    }

    public async Task<bool> MarkDoneAsync(ReminderOccurrence occurrence)
    {
        var result = await reminders.MarkDoneAsync(occurrence.ReminderId, occurrence.Date, occurrence.Time);
        if (result.IsSucceeded)
        {
            notifications.DismissReminder(occurrence);
            await RefreshAsync();
        }

        return result.IsSucceeded;
    }
}

/// <summary>
/// The sync target the user picked in Settings: Google Drive, a local folder, or none.
/// Chosen on every call, so switching in Settings applies at once.
/// </summary>
public sealed class SyncTargetSelector(AppSettings settings, GoogleDriveSyncTarget drive, IGoogleAuth auth) : ISyncTarget
{
    private FolderSyncTarget? _folder;
    private string? _folderPath;

    public bool IsAvailable => Current is { } target && target.IsAvailable;

    public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken = default)
        => Require().ListAsync(folder, cancellationToken);

    public Task<string?> ReadTextAsync(string path, CancellationToken cancellationToken = default)
        => Require().ReadTextAsync(path, cancellationToken);

    public Task WriteTextAsync(string path, string content, CancellationToken cancellationToken = default)
        => Require().WriteTextAsync(path, content, cancellationToken);

    public Task<IReadOnlyList<RequestFile>> ListRequestsAsync(CancellationToken cancellationToken = default)
        => Require().ListRequestsAsync(cancellationToken);

    private ISyncTarget? Current => settings.SyncMode switch
    {
        SyncMode.GoogleDrive when auth.HasCredentials => drive,
        SyncMode.Folder when settings.SyncFolder.Length > 0 => Folder(settings.SyncFolder),
        _ => null,
    };

    private ISyncTarget Require()
        => Current ?? throw new SyncUnavailableException("المزامنة مو مفعّلة.");

    private FolderSyncTarget Folder(string path)
    {
        if (_folder is null || _folderPath != path)
        {
            _folder = new FolderSyncTarget(path);
            _folderPath = path;
        }

        return _folder;
    }
}


/// <summary>What the phone heard, and the recording when the phone kept it.</summary>
public sealed record VoiceInputResult(string Transcript, string? AudioType, byte[]? Audio, string? Error = null)
{
    public bool HasAudio => Audio is { Length: > 0 } && AudioType is not null;
}

/// <summary>
/// Spoken commands, recognised inside the app (Android's speech recogniser) so the page shows the words as they come.
/// Elsewhere it isn't offered (<see cref="IsSupported"/> is false).
/// </summary>
public interface IVoiceInput
{
    bool IsSupported { get; }

    /// <summary>Whether a recording can be played back here.</summary>
    bool CanPlay { get; }

    /// <summary>Listens until the speaker stops or <see cref="Finish"/>. Null when cancelled.</summary>
    Task<VoiceInputResult?> ListenAsync(IProgress<string>? partial = null);

    /// <summary>"Done talking": stop listening and give what was heard.</summary>
    void Finish();

    /// <summary>Drop this one.</summary>
    void Cancel();

    Task PlayAsync(string contentType, string base64);

    void Stop();
}

internal sealed class NoVoiceInput : IVoiceInput
{
    public bool IsSupported => false;

    public bool CanPlay => false;

    public Task<VoiceInputResult?> ListenAsync(IProgress<string>? partial = null) => Task.FromResult<VoiceInputResult?>(null);

    public void Finish() { }

    public void Cancel() { }

    public Task PlayAsync(string contentType, string base64) => Task.CompletedTask;

    public void Stop() { }
}
