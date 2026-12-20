namespace Sijil.Sync.Services;

/// <summary>
/// One full sync: events both ways, backups, then the Claude inbox and summary.
/// The app calls this on start, when it goes to the background, and every few minutes while open.
/// </summary>
public sealed class SyncCoordinator(EventLogSync eventLog, BackupMirror backups, ClaudeBridge claude, Abstractions.ISyncTarget target)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<SyncCoordinatorReport> RunAsync(CancellationToken cancellationToken = default)
    {
        if (!target.IsAvailable)
            return SyncCoordinatorReport.Skipped;

        // Overlapping runs would only redo the same work.
        if (!await _gate.WaitAsync(TimeSpan.Zero, cancellationToken))
            return SyncCoordinatorReport.Skipped;

        try
        {
            var inboxItems = await claude.ImportInboxAsync(cancellationToken)
                             + await claude.ImportRequestsAsync(cancellationToken);
            var events = await eventLog.SyncAsync(cancellationToken);
            var backupsCopied = await backups.MirrorAsync(cancellationToken);
            var summaryWritten = await claude.WriteSummaryAsync(cancellationToken);

            return new SyncCoordinatorReport(false, events, backupsCopied, inboxItems, summaryWritten);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or GoogleDrive.SyncUnavailableException)
        {
            // Offline or signed out: the log is safe locally, the next run catches up.
            return SyncCoordinatorReport.Skipped with { Error = exception.Message };
        }
        finally
        {
            _gate.Release();
        }
    }
}

public sealed record SyncCoordinatorReport(
    bool WasSkipped,
    SyncReport? Events,
    int BackupsCopied,
    int InboxItemsImported,
    bool SummaryWritten)
{
    public string? Error { get; init; }

    public static SyncCoordinatorReport Skipped { get; } = new(true, null, 0, 0, false);
}
