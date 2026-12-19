using System.Net.Http.Headers;
using System.Text.Json;
using Sijil.Core.Results;

namespace Sijil.App.Services;

/// <summary>The installed app's version. Implemented per platform.</summary>
public interface IAppVersion
{
    /// <summary>The build number (Android versionCode). Every release raises it.</summary>
    int Build { get; }

    /// <summary>The version people read, like 1.0.12.</summary>
    string Display { get; }
}

/// <summary>A newer release on GitHub.</summary>
public sealed record AppUpdate(int Build, string Version, Uri DownloadUrl, string? Notes);

/// <summary>
/// Looks for a newer release on GitHub. Releases are tagged <c>v1.0.{build}</c> by the release
/// workflow and carry the signed APK, so updating is: download, tap, install over the old one.
/// </summary>
public sealed class UpdateChecker(HttpClient http, IAppVersion version, IKeyValueStore store)
{
    /// <summary>The GitHub repository releases come from.</summary>
    public const string Repository = "OsamaAlRashed/Sijil";

    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(12);
    private const string LastCheckedKey = "updates.lastChecked";

    public AppUpdate? Available { get; private set; }

    public IAppVersion Installed => version;

    public static Uri ReleasesPage { get; } = new($"https://github.com/{Repository}/releases/latest");

    public event Action? Changed;

    /// <summary>Checks at most twice a day. Failures stay quiet: the next check tries again.</summary>
    public async Task CheckIfDueAsync(CancellationToken cancellationToken = default)
    {
        if (DateTimeOffset.TryParse(store.Get(LastCheckedKey, string.Empty), out var last)
            && DateTimeOffset.UtcNow - last < CheckEvery)
            return;

        await CheckAsync(cancellationToken);
    }

    /// <summary>Asks GitHub for the latest release. Succeeds with null when this is already the newest.</summary>
    public async Task<SijilResult<AppUpdate?>> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Sijil", version.Display));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return SijilResult.Failed<AppUpdate?>($"GitHub رجّع {(int)response.StatusCode}.");

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            var release = await JsonSerializer.DeserializeAsync<JsonElement>(body, cancellationToken: cancellationToken);

            store.Set(LastCheckedKey, DateTimeOffset.UtcNow.ToString("O"));

            var found = Parse(release);
            Available = found is not null && found.Build > version.Build ? found : null;
            Changed?.Invoke();

            return SijilResult.Success(Available);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            return SijilResult.Failed<AppUpdate?>("ما قدرت أوصل لـ GitHub.");
        }
    }

    /// <summary>Reads a release: build from the tag's last number, and the first .apk asset.</summary>
    internal static AppUpdate? Parse(JsonElement release)
    {
        if (!release.TryGetProperty("tag_name", out var tagElement) || tagElement.GetString() is not { } tag)
            return null;

        var version = tag.TrimStart('v', 'V');
        if (!int.TryParse(version[(version.LastIndexOf('.') + 1)..], out var build))
            return null;

        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;

            if (name is not null && name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)
                && Uri.TryCreate(url, UriKind.Absolute, out var download))
            {
                var notes = release.TryGetProperty("body", out var b) ? b.GetString() : null;
                return new AppUpdate(build, version, download, string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());
            }
        }

        return null;
    }
}
