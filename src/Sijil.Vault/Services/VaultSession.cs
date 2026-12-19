using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Sijil.Core.Abstractions;
using Sijil.Core.Results;
using Sijil.Vault.Abstractions;
using Sijil.Vault.Crypto;
using Sijil.Vault.Models;

namespace Sijil.Vault.Services;

/// <summary>
/// Vault settings.
/// </summary>
public sealed class VaultOptions
{
    /// <summary>The vault locks itself after this long without use.</summary>
    public TimeSpan AutoLockAfter { get; set; } = TimeSpan.FromMinutes(2);

    public int MinimumMasterPasswordLength { get; set; } = 10;
}

/// <inheritdoc/>
public sealed class VaultSession(
    IVaultStorage storage,
    IDateTimeProvider dateTimeProvider,
    IOptions<VaultOptions> options) : IVaultSession
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Lock _lock = new();
    private byte[]? _key;
    private KdfParameters? _kdf;
    private List<VaultEntry> _entries = [];
    private DateTimeOffset _lastUsed;

    /// <inheritdoc/>
    public bool IsUnlocked
    {
        get
        {
            lock (_lock)
            {
                LockIfIdle();
                return _key is not null;
            }
        }
    }

    /// <inheritdoc/>
    public async Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
        => await storage.ReadAsync(cancellationToken) is not null;

    /// <inheritdoc/>
    public async Task<SijilResult<bool>> CreateAsync(string masterPassword, CancellationToken cancellationToken = default)
    {
        if (masterPassword.Length < options.Value.MinimumMasterPasswordLength)
            return SijilResult.Failed<bool>($"كلمة السر الرئيسية لازم تكون {options.Value.MinimumMasterPasswordLength} أحرف على الأقل.");

        if (await ExistsAsync(cancellationToken))
            return SijilResult.Failed<bool>("في خزنة أصلاً.");

        var kdf = KdfParameters.CreateDefault();
        var key = KeyDerivation.DeriveKey(masterPassword, kdf);

        lock (_lock)
            Open(key, kdf, []);

        return await PersistAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<SijilResult<bool>> UnlockAsync(string masterPassword, CancellationToken cancellationToken = default)
    {
        var content = await storage.ReadAsync(cancellationToken);
        if (content is null)
            return SijilResult.Failed<bool>("لسا ما في خزنة.");

        var file = JsonSerializer.Deserialize<VaultFile>(content, JsonOptions);
        if (file is null || file.FormatVersion > VaultFile.CurrentFormat)
            return SijilResult.Failed<bool>("هالخزنة معمولة بنسخة أحدث من سِجِل.");

        var key = KeyDerivation.DeriveKey(masterPassword, file.Kdf);

        var plaintext = VaultCipher.Decrypt(key, file.Data);
        if (plaintext.IsFailed)
        {
            CryptographicOperations.ZeroMemory(key);
            return SijilResult.Failed<bool>(plaintext.Message);
        }

        var entries = JsonSerializer.Deserialize<List<VaultEntry>>(plaintext.Value, JsonOptions) ?? [];
        CryptographicOperations.ZeroMemory(plaintext.Value);

        lock (_lock)
            Open(key, file.Kdf, entries);

        return true;
    }

    /// <inheritdoc/>
    public void Lock()
    {
        lock (_lock)
        {
            if (_key is not null)
                CryptographicOperations.ZeroMemory(_key);

            _key = null;
            _kdf = null;
            _entries = [];
        }
    }

    /// <inheritdoc/>
    public SijilResult<IReadOnlyList<VaultEntry>> GetEntries()
    {
        lock (_lock)
        {
            if (!Touch())
                return SijilResult.Failed<IReadOnlyList<VaultEntry>>("الخزنة مسكّرة.");

            return _entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    /// <inheritdoc/>
    public async Task<SijilResult<VaultEntry>> SaveEntryAsync(VaultEntry entry, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrEmpty(entry.Secret))
            return SijilResult.Failed<VaultEntry>("الحساب بدو اسم وكلمة سر.");

        var saved = entry with
        {
            Id = entry.Id == Guid.Empty ? Guid.NewGuid() : entry.Id,
            UpdatedAt = dateTimeProvider.Now,
        };

        lock (_lock)
        {
            if (!Touch())
                return SijilResult.Failed<VaultEntry>("الخزنة مسكّرة.");

            _entries.RemoveAll(e => e.Id == saved.Id);
            _entries.Add(saved);
        }

        var persisted = await PersistAsync(cancellationToken);

        return persisted.Map(_ => saved);
    }

    /// <inheritdoc/>
    public async Task<SijilResult<bool>> DeleteEntryAsync(Guid entryId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (!Touch())
                return SijilResult.Failed<bool>("الخزنة مسكّرة.");

            if (_entries.RemoveAll(e => e.Id == entryId) == 0)
                return SijilResult.Failed<bool>("الحساب مو موجود.");
        }

        return await PersistAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public SijilResult<IReadOnlyList<IReadOnlyList<VaultEntry>>> FindReusedSecrets()
    {
        lock (_lock)
        {
            if (!Touch())
                return SijilResult.Failed<IReadOnlyList<IReadOnlyList<VaultEntry>>>("الخزنة مسكّرة.");

            return _entries
                .GroupBy(e => e.Secret, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => (IReadOnlyList<VaultEntry>)g.ToList())
                .ToList();
        }
    }

    private async Task<SijilResult<bool>> PersistAsync(CancellationToken cancellationToken)
    {
        string content;

        lock (_lock)
        {
            if (_key is null || _kdf is null)
                return SijilResult.Failed<bool>("الخزنة مسكّرة.");

            var plaintext = JsonSerializer.SerializeToUtf8Bytes(_entries, JsonOptions);
            var data = VaultCipher.Encrypt(_key, plaintext);
            CryptographicOperations.ZeroMemory(plaintext);

            content = JsonSerializer.Serialize(new VaultFile(VaultFile.CurrentFormat, _kdf, data), JsonOptions);
        }

        await storage.WriteAsync(content, cancellationToken);

        return true;
    }

    // Must be called inside _lock.
    private void Open(byte[] key, KdfParameters kdf, List<VaultEntry> entries)
    {
        if (_key is not null)
            CryptographicOperations.ZeroMemory(_key);

        _key = key;
        _kdf = kdf;
        _entries = entries;
        _lastUsed = dateTimeProvider.Now;
    }

    // Must be called inside _lock. Returns false when locked.
    private bool Touch()
    {
        LockIfIdle();

        if (_key is null)
            return false;

        _lastUsed = dateTimeProvider.Now;
        return true;
    }

    // Must be called inside _lock.
    private void LockIfIdle()
    {
        if (_key is not null && dateTimeProvider.Now - _lastUsed > options.Value.AutoLockAfter)
        {
            CryptographicOperations.ZeroMemory(_key);
            _key = null;
            _kdf = null;
            _entries = [];
        }
    }
}
