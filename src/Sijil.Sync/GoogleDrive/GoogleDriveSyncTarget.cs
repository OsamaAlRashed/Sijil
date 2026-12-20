using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Sijil.Sync.Abstractions;
using Sijil.Sync.Options;

namespace Sijil.Sync.GoogleDrive;

/// <summary>
/// Syncs through the Google Drive REST API, inside one visible folder ("Sijil") in My Drive,
/// so Claude's Drive connector can read the summary there.
/// </summary>
public sealed class GoogleDriveSyncTarget(
    HttpClient http,
    IGoogleAuth auth,
    IOptionsMonitor<GoogleDriveOptions> options) : ISyncTarget
{
    private const string FilesEndpoint = "https://www.googleapis.com/drive/v3/files";
    private const string UploadEndpoint = "https://www.googleapis.com/upload/drive/v3/files";
    private const string FolderMimeType = "application/vnd.google-apps.folder";
    private const string GoogleDocMimeType = "application/vnd.google-apps.document";

    // Relative path ("events/phone") → Drive id. "" is the Sijil folder itself.
    private readonly ConcurrentDictionary<string, string> _ids = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public bool IsAvailable => auth.HasCredentials;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken = default)
    {
        var folderId = await ResolveAsync(folder, isFolder: true, create: false, cancellationToken);
        if (folderId is null)
            return [];

        var children = await QueryAsync($"'{folderId}' in parents and trashed = false", cancellationToken);
        return children.Select(c => c.Name).Order(StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc/>
    public async Task<string?> ReadTextAsync(string path, CancellationToken cancellationToken = default)
    {
        var fileId = await ResolveAsync(path, isFolder: false, create: false, cancellationToken);
        if (fileId is null)
            return null;

        using var request = await AuthorizedAsync(HttpMethod.Get, $"{FilesEndpoint}/{fileId}?alt=media", cancellationToken);
        using var response = await http.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            _ids.TryRemove(Normalize(path), out _);
            return null;
        }

        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task WriteTextAsync(string path, string content, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(path);
        var existingId = await ResolveAsync(normalized, isFolder: false, create: false, cancellationToken);

        if (existingId is not null)
        {
            using var update = await AuthorizedAsync(HttpMethod.Patch, $"{UploadEndpoint}/{existingId}?uploadType=media", cancellationToken);
            update.Content = new StringContent(content, Encoding.UTF8, MimeTypeOf(normalized));

            using var updated = await http.SendAsync(update, cancellationToken);
            if (updated.StatusCode != HttpStatusCode.NotFound)
            {
                await EnsureSuccessAsync(updated, cancellationToken);
                return;
            }

            // Deleted on Drive since we cached it: create it again.
            _ids.TryRemove(normalized, out _);
        }

        var (parentPath, name) = Split(normalized);
        var parentId = await ResolveAsync(parentPath, isFolder: true, create: true, cancellationToken)
            ?? throw new InvalidOperationException($"Couldn't create '{parentPath}' on Drive.");

        using var create = await AuthorizedAsync(HttpMethod.Post, $"{UploadEndpoint}?uploadType=multipart&fields=id", cancellationToken);
        create.Content = new MultipartContent("related")
        {
            JsonContent(new { name, parents = new[] { parentId } }),
            new StringContent(content, Encoding.UTF8, MimeTypeOf(normalized)),
        };

        using var created = await http.SendAsync(create, cancellationToken);
        await EnsureSuccessAsync(created, cancellationToken);

        _ids[normalized] = await ReadIdAsync(created, cancellationToken);
    }

    /// <summary>
    /// Every file named <c>SijilRequest…</c> anywhere in Drive. Claude's Drive connector creates them, often as Google Docs,
    /// so those are exported as plain text. Needs the <c>drive.readonly</c> scope: <c>drive.file</c> alone can't see them.
    /// </summary>
    public async Task<IReadOnlyList<RequestFile>> ListRequestsAsync(CancellationToken cancellationToken = default)
    {
        // Without drive.readonly, Drive only shows Sijil its own files: there'd be nothing to find.
        if (!auth.CanReadRequests)
            return [];

        var query = $"name contains '{SyncPaths.RequestFilePrefix}' and trashed = false and mimeType != '{FolderMimeType}'";
        var files = new List<RequestFile>();

        foreach (var file in await QueryAsync(query, cancellationToken, withMimeType: true))
        {
            if (!file.Name.StartsWith(SyncPaths.RequestFilePrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var url = file.MimeType == GoogleDocMimeType
                ? $"{FilesEndpoint}/{file.Id}/export?mimeType=text/plain"
                : $"{FilesEndpoint}/{file.Id}?alt=media";

            using var request = await AuthorizedAsync(HttpMethod.Get, url, cancellationToken);
            using var response = await http.SendAsync(request, cancellationToken);

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
                continue;

            await EnsureSuccessAsync(response, cancellationToken);
            files.Add(new RequestFile(file.Id, file.Name, await response.Content.ReadAsStringAsync(cancellationToken)));
        }

        return files;
    }

    /// <summary>
    /// Finds (and optionally creates) the Drive id of a relative path, one segment at a time, caching as it goes.
    /// </summary>
    private async Task<string?> ResolveAsync(string path, bool isFolder, bool create, CancellationToken cancellationToken)
    {
        var normalized = Normalize(path);
        if (_ids.TryGetValue(normalized, out var cached))
            return cached;

        var rootId = await ResolveRootAsync(create, cancellationToken);
        if (rootId is null || normalized.Length == 0)
            return rootId;

        var segments = normalized.Split('/');
        var parentId = rootId;
        var current = string.Empty;

        for (var i = 0; i < segments.Length; i++)
        {
            current = current.Length == 0 ? segments[i] : $"{current}/{segments[i]}";
            var segmentIsFolder = i < segments.Length - 1 || isFolder;

            if (_ids.TryGetValue(current, out var known))
            {
                parentId = known;
                continue;
            }

            var found = await FindChildAsync(parentId, segments[i], segmentIsFolder, cancellationToken);

            if (found is null)
            {
                if (!create || !segmentIsFolder)
                    return null;

                found = await CreateFolderAsync(parentId, segments[i], cancellationToken);
            }

            _ids[current] = found;
            parentId = found;
        }

        return parentId;
    }

    private async Task<string?> ResolveRootAsync(bool create, CancellationToken cancellationToken)
    {
        if (_ids.TryGetValue(string.Empty, out var rootId))
            return rootId;

        var name = options.CurrentValue.FolderName;
        var found = await FindChildAsync("root", name, isFolder: true, cancellationToken);

        if (found is null && create)
            found = await CreateFolderAsync("root", name, cancellationToken);

        if (found is not null)
            _ids[string.Empty] = found;

        return found;
    }

    private async Task<string?> FindChildAsync(string parentId, string name, bool isFolder, CancellationToken cancellationToken)
    {
        var mimeFilter = isFolder ? $" and mimeType = '{FolderMimeType}'" : $" and mimeType != '{FolderMimeType}'";
        var matches = await QueryAsync($"name = '{Escape(name)}' and '{parentId}' in parents and trashed = false{mimeFilter}", cancellationToken);

        return matches.FirstOrDefault()?.Id;
    }

    private async Task<string> CreateFolderAsync(string parentId, string name, CancellationToken cancellationToken)
    {
        using var request = await AuthorizedAsync(HttpMethod.Post, $"{FilesEndpoint}?fields=id", cancellationToken);
        request.Content = JsonContent(new { name, mimeType = FolderMimeType, parents = new[] { parentId } });

        using var response = await http.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);

        return await ReadIdAsync(response, cancellationToken);
    }

    private async Task<List<DriveItem>> QueryAsync(string query, CancellationToken cancellationToken, bool withMimeType = false)
    {
        var items = new List<DriveItem>();
        string? pageToken = null;

        do
        {
            var url = $"{FilesEndpoint}?q={Uri.EscapeDataString(query)}&spaces=drive&pageSize=1000&fields=nextPageToken,files(id,name{(withMimeType ? ",mimeType" : "")})"
                      + (pageToken is null ? "" : $"&pageToken={Uri.EscapeDataString(pageToken)}");

            using var request = await AuthorizedAsync(HttpMethod.Get, url, cancellationToken);
            using var response = await http.SendAsync(request, cancellationToken);
            await EnsureSuccessAsync(response, cancellationToken);

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

            foreach (var file in json.RootElement.GetProperty("files").EnumerateArray())
                items.Add(new DriveItem(
                    file.GetProperty("id").GetString()!,
                    file.GetProperty("name").GetString()!,
                    file.TryGetProperty("mimeType", out var mime) ? mime.GetString() : null));

            pageToken = json.RootElement.TryGetProperty("nextPageToken", out var next) ? next.GetString() : null;
        }
        while (pageToken is not null);

        return items;
    }

    private async Task<HttpRequestMessage> AuthorizedAsync(HttpMethod method, string url, CancellationToken cancellationToken)
    {
        var token = await auth.GetAccessTokenAsync(cancellationToken);
        if (token.IsFailed)
            throw new SyncUnavailableException(token.Message);

        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        return request;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        // Signed in without the Drive permission (unticked on the consent page, or removed later): sign-in has to be redone.
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized
            && (body.Contains("ACCESS_TOKEN_SCOPE_INSUFFICIENT", StringComparison.Ordinal)
                || body.Contains("insufficientPermissions", StringComparison.Ordinal)
                || response.StatusCode == HttpStatusCode.Unauthorized))
        {
            throw new SyncUnavailableException(GoogleAuth.MissingDriveConsent);
        }

        throw new HttpRequestException($"Google Drive ({(int)response.StatusCode}): {DriveErrorMessage(body)}", null, response.StatusCode);
    }

    /// <summary>The human part of a Drive error body ("error.message"), or the start of the body.</summary>
    internal static string DriveErrorMessage(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("message", out var message))
                return message.GetString() ?? string.Empty;
        }
        catch (JsonException)
        {
            // Not JSON: fall through.
        }

        return body.Length <= 160 ? body : body[..160] + "…";
    }

    private static async Task<string> ReadIdAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return json.RootElement.GetProperty("id").GetString()!;
    }

    private static StringContent JsonContent(object value)
        => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private static string Normalize(string path) => path.Trim('/').Replace('\\', '/');

    private static (string Parent, string Name) Split(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? (string.Empty, path) : (path[..slash], path[(slash + 1)..]);
    }

    private static string Escape(string name) => name.Replace("\\", "\\\\").Replace("'", "\\'");

    private static string MimeTypeOf(string path) => Path.GetExtension(path) switch
    {
        ".md" => "text/markdown",
        ".json" or ".jsonl" or ".sijil" => "application/json",
        _ => "text/plain",
    };

    private sealed record DriveItem(string Id, string Name, string? MimeType = null);
}

/// <summary>
/// Sync can't run right now (signed out, revoked access). Not a bug: the coordinator reports it and stops.
/// </summary>
public sealed class SyncUnavailableException(string message) : Exception(message);
