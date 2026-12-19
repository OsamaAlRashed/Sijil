using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Vault.Abstractions;
using Sijil.Vault.Services;
using Sijil.Vault.Storage;

namespace Sijil.Vault.DependencyInjection;

/// <summary>
/// Extension methods to add the vault.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <param name="services">The service collection.</param>
    /// <param name="vaultFilePath">Where the encrypted vault file is kept (inside the app's data folder).</param>
    /// <param name="configure">Vault settings.</param>
    public static IServiceCollection AddSijilVault(
        this IServiceCollection services,
        string vaultFilePath,
        Action<VaultOptions>? configure = null)
    {
        services.AddOptions<VaultOptions>().Configure(configure ?? (_ => { }));
        services.TryAddSingleton<IVaultStorage>(new FileVaultStorage(vaultFilePath));
        services.TryAddSingleton<IVaultSession, VaultSession>();

        return services;
    }
}
