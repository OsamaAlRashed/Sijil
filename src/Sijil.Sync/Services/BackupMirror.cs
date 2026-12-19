using Microsoft.Extensions.Options;
using Sijil.Sync.Abstractions;
using Sijil.Sync.Options;

namespace Sijil.Sync.Services;

/// <summary>
/// Copies files listed in <see cref="SyncOptions.BackupFiles"/> into <c>backup/</c>, as they are.
/// The vault is backed up this way: its file is already encrypted, and this class can't read it.
/// </summary>
public sealed class BackupMirror(ISyncTarget target, IOptionsMonitor<SyncOptions> options)
{
    public async Task<int> MirrorAsync(CancellationToken cancellationToken = default)
    {
        var copied = 0;

        foreach (var (name, localPath) in options.CurrentValue.BackupFiles)
        {
            if (!File.Exists(localPath))
                continue;

            var content = await File.ReadAllTextAsync(localPath, cancellationToken);
            var remotePath = $"{SyncPaths.Backup}/{name}";

            if (await target.ReadTextAsync(remotePath, cancellationToken) == content)
                continue;

            await target.WriteTextAsync(remotePath, content, cancellationToken);
            copied++;
        }

        return copied;
    }
}
