using Sijil.Agenda.Models;
using Sijil.Sync.Abstractions;
using Sijil.Sync.GoogleDrive;
using Sijil.Sync.Targets;

namespace Sijil.App.Services;

/// <summary>Copies text (for the vault). Implemented per platform.</summary>
public interface IClipboardService
{
    Task SetTextAsync(string text);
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
