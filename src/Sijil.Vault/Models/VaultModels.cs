using Sijil.Vault.Crypto;

namespace Sijil.Vault.Models;

/// <summary>
/// One account in the vault.
/// </summary>
public sealed record VaultEntry(
    Guid Id,
    string Name,
    string? Username,
    string Secret,
    string? Url,
    string? Note,
    DateTimeOffset UpdatedAt);

/// <summary>
/// The vault file as stored on disk and on Drive: key-derivation settings in clear, everything else encrypted.
/// </summary>
internal sealed record VaultFile(int FormatVersion, KdfParameters Kdf, byte[] Data)
{
    public const int CurrentFormat = 1;
}
