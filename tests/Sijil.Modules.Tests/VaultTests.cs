using Microsoft.Extensions.Options;
using Sijil.Tests.Shared;
using Sijil.Vault.Models;
using Sijil.Vault.Services;
using Sijil.Vault.Storage;

namespace Sijil.Modules.Tests;

public sealed class VaultTests : IDisposable
{
    private const string MasterPassword = "correct horse battery";

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"sijil-vault-{Guid.NewGuid():N}.json");
    private readonly FakeDateTimeProvider _clock = new(FakeDateTimeProvider.At(2026, 12, 19, 22, 0));

    private VaultSession CreateSut()
        => new(new FileVaultStorage(_path), _clock, Options.Create(new VaultOptions()));

    private static VaultEntry Entry(string name, string secret)
        => new(Guid.Empty, name, "osama", secret, null, null, default);

    [Fact]
    public async Task Entries_ShouldSurviveLockAndUnlock()
    {
        // Arrange
        var sut = CreateSut();
        await sut.CreateAsync(MasterPassword);
        await sut.SaveEntryAsync(Entry("GitHub", "s3cret!"));

        // Act
        sut.Lock();
        var reopened = CreateSut();
        var unlocked = await reopened.UnlockAsync(MasterPassword);

        // Assert
        Assert.True(unlocked.IsSucceeded);
        Assert.Equal("s3cret!", Assert.Single(reopened.GetEntries().Value!).Secret);
    }

    [Fact]
    public async Task VaultFile_ShouldNotContainSecretsInClear()
    {
        var sut = CreateSut();
        await sut.CreateAsync(MasterPassword);
        await sut.SaveEntryAsync(Entry("GitHub", "s3cret!"));

        var onDisk = await File.ReadAllTextAsync(_path);

        Assert.DoesNotContain("s3cret!", onDisk);
        Assert.DoesNotContain("GitHub", onDisk);
    }

    [Fact]
    public async Task UnlockAsync_ShouldFail_WithTheWrongPassword()
    {
        await CreateSut().CreateAsync(MasterPassword);

        var result = await CreateSut().UnlockAsync("wrong password!!");

        Assert.True(result.IsFailed);
    }

    [Fact]
    public async Task Vault_ShouldLockItself_AfterInactivity()
    {
        var sut = CreateSut();
        await sut.CreateAsync(MasterPassword);

        _clock.Advance(TimeSpan.FromMinutes(3));

        Assert.False(sut.IsUnlocked);
        Assert.True(sut.GetEntries().IsFailed);
    }

    [Fact]
    public async Task FindReusedSecrets_ShouldGroupSharedPasswords()
    {
        var sut = CreateSut();
        await sut.CreateAsync(MasterPassword);
        await sut.SaveEntryAsync(Entry("Instagram", "same"));
        await sut.SaveEntryAsync(Entry("Netflix", "same"));
        await sut.SaveEntryAsync(Entry("GitHub", "unique"));

        var groups = sut.FindReusedSecrets().Value!;

        Assert.Equal(2, Assert.Single(groups).Count);
    }

    [Fact]
    public async Task CreateAsync_ShouldRefuse_AShortMasterPassword()
        => Assert.True((await CreateSut().CreateAsync("short")).IsFailed);

    public void Dispose()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }
}
