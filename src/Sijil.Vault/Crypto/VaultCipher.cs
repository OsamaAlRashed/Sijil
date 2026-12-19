using System.Security.Cryptography;
using Sijil.Core.Results;

namespace Sijil.Vault.Crypto;

/// <summary>
/// Authenticated encryption with AES-256-GCM from the BCL. No home-made cryptography.
/// Output layout: nonce (12) | tag (16) | ciphertext.
/// </summary>
internal static class VaultCipher
{
    public const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static byte[] Encrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plaintext)
    {
        var output = new byte[NonceSize + TagSize + plaintext.Length];
        var nonce = output.AsSpan(0, NonceSize);
        var tag = output.AsSpan(NonceSize, TagSize);
        var ciphertext = output.AsSpan(NonceSize + TagSize);

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        return output;
    }

    /// <summary>Fails (without throwing) when the key is wrong or the data was tampered with.</summary>
    public static SijilResult<byte[]> Decrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        if (data.Length < NonceSize + TagSize)
            return SijilResult.Failed<byte[]>("ملف الخزنة خربان.");

        var plaintext = new byte[data.Length - NonceSize - TagSize];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(data[..NonceSize], data[(NonceSize + TagSize)..], data.Slice(NonceSize, TagSize), plaintext);
        }
        catch (AuthenticationTagMismatchException)
        {
            return SijilResult.Failed<byte[]>("كلمة السر الرئيسية غلط.");
        }

        return plaintext;
    }
}
