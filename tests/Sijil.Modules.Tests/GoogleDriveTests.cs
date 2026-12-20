using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;
using Sijil.Core.Results;
using Sijil.Sync.GoogleDrive;
using Sijil.Tests.Shared;

namespace Sijil.Modules.Tests;

public partial class GoogleDriveSyncTargetTests
{
    private readonly FakeDrive _drive = new();

    private GoogleDriveSyncTarget CreateSut()
        => new(new HttpClient(_drive), new FakeGoogleAuth(), new StaticOptionsMonitor<GoogleDriveOptions>(new GoogleDriveOptions { ClientId = "id", ClientSecret = "secret" }));

    [Fact]
    public async Task WriteTextAsync_ShouldCreateTheFolderChain_AndReadBack()
    {
        var sut = CreateSut();

        await sut.WriteTextAsync("events/phone/2026-12.jsonl", "line");

        Assert.Equal("line", await sut.ReadTextAsync("events/phone/2026-12.jsonl"));
        Assert.Equal(new[] { "phone" }, await sut.ListAsync("events"));
        Assert.Equal(new[] { "Sijil", "events", "phone" }, _drive.FolderNames());
    }

    [Fact]
    public async Task WriteTextAsync_ShouldUpdateInPlace_WhenTheFileExists()
    {
        var sut = CreateSut();
        await sut.WriteTextAsync("claude/today.md", "v1");

        await sut.WriteTextAsync("claude/today.md", "v2");

        Assert.Equal("v2", await CreateSut().ReadTextAsync("claude/today.md"));
        Assert.Equal(1, _drive.FileCount("today.md"));
    }

    [Fact]
    public async Task ReadTextAsync_ShouldReturnNull_WhenMissing()
        => Assert.Null(await CreateSut().ReadTextAsync("claude/inbox.md"));

    [Fact]
    public void Pkce_ShouldMatchTheRfc7636Example()
        => Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", Pkce.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));

    private sealed class FakeGoogleAuth : IGoogleAuth
    {
        public bool HasCredentials => true;
        public string? AccountEmail => "osama@example.com";
        public Task InitializeAsync() => Task.CompletedTask;
        public Task<SijilResult<string>> SignInAsync(CancellationToken cancellationToken = default) => Task.FromResult(SijilResult.Success("osama@example.com"));
        public Task<SijilResult<string>> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(SijilResult.Success("token"));
        public Task SignOutAsync() => Task.CompletedTask;
    }

    /// <summary>
    /// Just enough of the Drive v3 REST API, in memory: list with q, create folder, multipart upload, media update, download.
    /// </summary>
    private sealed partial class FakeDrive : HttpMessageHandler
    {
        private const string Folder = "application/vnd.google-apps.folder";
        private readonly List<Item> _items = [];

        public string[] FolderNames() => _items.Where(i => i.MimeType == Folder).Select(i => i.Name).ToArray();

        public int FileCount(string name) => _items.Count(i => i.Name == name);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);

            var url = request.RequestUri!;
            var query = HttpUtility.ParseQueryString(url.Query);
            var path = url.AbsolutePath;

            if (request.Method == HttpMethod.Get && path == "/drive/v3/files")
                return Json(new { files = Filter(query["q"]!).Select(i => new { id = i.Id, name = i.Name }) });

            if (request.Method == HttpMethod.Get && path.StartsWith("/drive/v3/files/") && query["alt"] == "media")
            {
                var item = _items.SingleOrDefault(i => i.Id == path.Split('/')[^1]);
                return item is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage { Content = new StringContent(item.Content) };
            }

            if (request.Method == HttpMethod.Post && path == "/drive/v3/files")
            {
                using var meta = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                return Json(new { id = Add(meta.RootElement, string.Empty).Id });
            }

            if (request.Method == HttpMethod.Post && path == "/upload/drive/v3/files")
            {
                var parts = ((MultipartContent)request.Content!).ToList();
                using var meta = JsonDocument.Parse(await parts[0].ReadAsStringAsync(cancellationToken));
                return Json(new { id = Add(meta.RootElement, await parts[1].ReadAsStringAsync(cancellationToken)).Id });
            }

            if (request.Method == HttpMethod.Patch && path.StartsWith("/upload/drive/v3/files/"))
            {
                var item = _items.Single(i => i.Id == path.Split('/')[^1]);
                item.Content = await request.Content!.ReadAsStringAsync(cancellationToken);
                return Json(new { id = item.Id });
            }

            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }

        private Item Add(JsonElement meta, string content)
        {
            var item = new Item(
                Guid.NewGuid().ToString("N"),
                meta.GetProperty("name").GetString()!,
                meta.GetProperty("parents")[0].GetString()!,
                meta.TryGetProperty("mimeType", out var mime) ? mime.GetString()! : "text/plain") { Content = content };

            _items.Add(item);
            return item;
        }

        private IEnumerable<Item> Filter(string q)
        {
            var parent = ParentClause().Match(q).Groups[1].Value;
            var name = NameClause().Match(q) is { Success: true } m ? m.Groups[1].Value.Replace("\\'", "'") : null;
            var onlyFolders = q.Contains($"mimeType = '{Folder}'");
            var noFolders = q.Contains($"mimeType != '{Folder}'");

            return _items.Where(i => i.Parent == parent
                && (name is null || i.Name == name)
                && (!onlyFolders || i.MimeType == Folder)
                && (!noFolders || i.MimeType != Folder));
        }

        private static HttpResponseMessage Json(object value)
            => new() { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };

        [GeneratedRegex(@"'([^']+)' in parents")]
        private static partial Regex ParentClause();

        [GeneratedRegex(@"name = '((?:[^'\\]|\\.)*)'")]
        private static partial Regex NameClause();

        private sealed record Item(string Id, string Name, string Parent, string MimeType)
        {
            public string Content { get; set; } = string.Empty;
        }
    }
}

public class DriveErrorTests
{
    [Fact]
    public void DriveErrorMessage_Should_KeepOnlyTheMessage_When_TheBodyIsGoogleJson()
        => Assert.Equal("File not found: x.", Sijil.Sync.GoogleDrive.GoogleDriveSyncTarget.DriveErrorMessage("{\"error\":{\"code\":404,\"message\":\"File not found: x.\"}}"));
}
