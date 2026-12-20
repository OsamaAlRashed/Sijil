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

    /// <summary>
    /// Files Claude left for Sijil. By default the files in <c>claude/requests</c>;
    /// Google Drive looks for any file named <c>SijilRequest…</c>, because Claude's connector can create files but not edit Sijil's.
    /// </summary>
    async Task<IReadOnlyList<RequestFile>> ListRequestsAsync(CancellationToken cancellationToken = default)
    {
        var files = new List<RequestFile>();

        foreach (var name in await ListAsync(Options.SyncPaths.ClaudeRequests, cancellationToken))
        {
            var path = $"{Options.SyncPaths.ClaudeRequests}/{name}";
            if (await ReadTextAsync(path, cancellationToken) is { } content)
                files.Add(new RequestFile(path, name, content));
        }

        return files;
    }
}

/// <summary>A file of requests from Claude. <see cref="Id"/> stays the same for the file's life.</summary>
public sealed record RequestFile(string Id, string Name, string Content);
