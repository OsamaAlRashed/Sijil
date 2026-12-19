using Sijil.Core.Results;
using Sijil.Vault.Models;

namespace Sijil.Vault.Abstractions;

/// <summary>
/// Where the encrypted vault file lives. It never goes through the event log.
/// </summary>
public interface IVaultStorage
{
    Task<string?> ReadAsync(CancellationToken cancellationToken = default);

    Task WriteAsync(string content, CancellationToken cancellationToken = default);
}

/// <summary>
/// The vault while the app runs: locked by default, unlocked with the master password, locked again after inactivity.
/// </summary>
public interface IVaultSession
{
    bool IsUnlocked { get; }

    Task<bool> ExistsAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a new, empty vault protected by <paramref name="masterPassword"/>, and unlocks it.</summary>
    Task<SijilResult<bool>> CreateAsync(string masterPassword, CancellationToken cancellationToken = default);

    Task<SijilResult<bool>> UnlockAsync(string masterPassword, CancellationToken cancellationToken = default);

    /// <summary>Forgets the key and the decrypted entries.</summary>
    void Lock();

    SijilResult<IReadOnlyList<VaultEntry>> GetEntries();

    Task<SijilResult<VaultEntry>> SaveEntryAsync(VaultEntry entry, CancellationToken cancellationToken = default);

    Task<SijilResult<bool>> DeleteEntryAsync(Guid entryId, CancellationToken cancellationToken = default);

    /// <summary>Groups of entries sharing the same password.</summary>
    SijilResult<IReadOnlyList<IReadOnlyList<VaultEntry>>> FindReusedSecrets();
}
