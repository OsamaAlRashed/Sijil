using Sijil.Sync.Abstractions;

namespace Sijil.Sync.Targets;

/// <summary>
/// Mirrors to a local folder. On Windows and Mac, point it at a folder inside "Google Drive for desktop":
/// Drive's own client does the uploading, so Sijil needs no Google credentials there.
/// </summary>
public sealed class FolderSyncTarget : ISyncTarget
{
    private readonly string _root;

    public FolderSyncTarget(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = Path.GetFullPath(root);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken = default)
    {
        var path = Resolve(folder);

        IReadOnlyList<string> names = Directory.Exists(path)
            ? Directory.EnumerateFileSystemEntries(path).Select(Path.GetFileName).OfType<string>().Order().ToList()
            : [];

        return Task.FromResult(names);
    }

    /// <inheritdoc/>
    public async Task<string?> ReadTextAsync(string path, CancellationToken cancellationToken = default)
    {
        var full = Resolve(path);
        return File.Exists(full) ? await File.ReadAllTextAsync(full, cancellationToken) : null;
    }

    /// <inheritdoc/>
    public async Task WriteTextAsync(string path, string content, CancellationToken cancellationToken = default)
    {
        var full = Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        var temporary = full + ".tmp";
        await File.WriteAllTextAsync(temporary, content, cancellationToken);
        File.Move(temporary, full, overwrite: true);
    }

    /// <summary>Maps a relative path into the root, refusing anything that would escape it.</summary>
    private string Resolve(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar)));

        if (full != _root && !full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException($"'{relative}' is outside the sync folder.", nameof(relative));

        return full;
    }
}
