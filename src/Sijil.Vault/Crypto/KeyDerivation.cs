using System.Security.Cryptography;
using System.Text;

namespace Sijil.Vault.Crypto;

/// <summary>
/// How the vault key was derived from the master password. Stored (unencrypted) in the vault file.
/// </summary>
public sealed record KdfParameters(string Algorithm, int Iterations, byte[] Salt)
{
    /// <summary>PBKDF2-SHA256 with OWASP's recommended iteration count.</summary>
    public static KdfParameters CreateDefault()
        => new(KeyDerivation.Pbkdf2Sha256, 600_000, RandomNumberGenerator.GetBytes(16));
}

/// <summary>
/// Turns the master password into the vault key. The master password itself is never stored.
/// </summary>
/// <remarks>
/// PBKDF2 is what the BCL offers on every platform MAUI targets. Argon2id is stronger against GPUs;
/// the algorithm name is stored with the vault so it can be upgraded later without breaking old vaults.
/// </remarks>
internal static class KeyDerivation
{
    public const string Pbkdf2Sha256 = "PBKDF2-SHA256";

    public static byte[] DeriveKey(string masterPassword, KdfParameters parameters)
    {
        if (parameters.Algorithm != Pbkdf2Sha256)
            throw new NotSupportedException($"Key derivation '{parameters.Algorithm}' isn't supported by this version.");

        return Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(masterPassword),
            parameters.Salt,
            parameters.Iterations,
            HashAlgorithmName.SHA256,
            VaultCipher.KeySize);
    }
}
