namespace Sijil.Sync.Options;

/// <summary>
/// What gets synced, and what the daily summary for Claude may contain.
/// The vault is not an option here: nothing in this project can reach it.
/// </summary>
public sealed class SyncOptions
{
    public bool WriteClaudeSummary { get; set; } = true;

    public bool SummaryIncludesAgenda { get; set; } = true;

    public bool SummaryIncludesPrayerAndWird { get; set; } = true;

    /// <summary>Only pinned notes go into the summary, never the whole notebook.</summary>
    public bool SummaryIncludesPinnedNotes { get; set; } = true;

    public bool ImportClaudeInbox { get; set; } = true;

    /// <summary>
    /// Local files copied as-is into <c>backup/</c> (for example the already-encrypted vault file).
    /// Key: the name on Drive. Value: the local path.
    /// </summary>
    public Dictionary<string, string> BackupFiles { get; } = [];
}

/// <summary>
/// Where Sijil writes inside the sync folder.
/// </summary>
public static class SyncPaths
{
    public const string Events = "events";
    public const string Claude = "claude";
    public const string Backup = "backup";

    public const string ClaudeSummary = "claude/today.md";
    public const string ClaudeInbox = "claude/inbox.md";
    public const string ClaudeRequests = "claude/requests";

    /// <summary>What Claude names its request files on Drive, so Sijil can find them anywhere.</summary>
    public const string RequestFilePrefix = "SijilRequest";

    public static string EventFile(string deviceId, DateTimeOffset month)
        => $"{Events}/{deviceId}/{month.UtcDateTime:yyyy-MM}.jsonl";
}
