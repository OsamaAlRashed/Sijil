namespace Sijil.Sync.Abstractions;

/// <summary>
/// A place files are mirrored to: a Google Drive folder, or anything else that holds files.
/// Paths are relative and use '/' (for example <c>events/phone/2026-12.jsonl</c>).
/// </summary>
public interface ISyncTarget
{
    /// <summary>False until the user sets sync up (signs in to Drive or picks a folder).</summary>
    bool IsAvailable => true;

    /// <summary>The names of the files and folders directly inside <paramref name="folder"/>. Empty if it doesn't exist.</summary>
    Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken = default);

    /// <summary>The file's text, or null when it doesn't exist.</summary>
    Task<string?> ReadTextAsync(string path, CancellationToken cancellationToken = default);

    Task WriteTextAsync(string path, string content, CancellationToken cancellationToken = default);
}
