using Sijil.Vault.Abstractions;

namespace Sijil.Vault.Storage;

/// <summary>
/// Keeps the vault in one file. Writes go to a temporary file first, so a crash never leaves half a vault.
/// </summary>
public sealed class FileVaultStorage(string path) : IVaultStorage
{
    /// <inheritdoc/>
    public async Task<string?> ReadAsync(CancellationToken cancellationToken = default)
        => File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken) : null;

    /// <inheritdoc/>
    public async Task WriteAsync(string content, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);

        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, content, cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }
}
