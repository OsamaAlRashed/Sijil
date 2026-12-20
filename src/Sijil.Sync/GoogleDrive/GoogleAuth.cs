using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.Extensions.Options;
using Sijil.Core.Abstractions;
using Sijil.Core.Results;

namespace Sijil.Sync.GoogleDrive;

/// <summary>
/// The OAuth client created in Google Cloud Console (type "Desktop app"), entered once in Settings.
/// A desktop client's secret isn't confidential: Google documents it as safe to ship.
/// </summary>
public sealed class GoogleDriveOptions
{
    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>The folder in "My Drive" that holds everything Sijil syncs.</summary>
    public string FolderName { get; set; } = "Sijil";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

/// <summary>Keeps tokens in the platform's secure storage (Keychain, Keystore, DPAPI).</summary>
public interface ISecureStore
{
    Task<string?> GetAsync(string key);

    Task SetAsync(string key, string value);

    void Remove(string key);
}

/// <summary>Opens the system browser. Implemented by the app.</summary>
public interface IBrowserLauncher
{
    Task OpenAsync(Uri uri);
}

/// <summary>
/// Google sign-in for Drive, and fresh access tokens afterwards.
/// </summary>
public interface IGoogleAuth
{
    /// <summary>Known synchronously so the sync target can say whether it's usable.</summary>
    bool HasCredentials { get; }

    string? AccountEmail { get; }

    /// <summary>
    /// True when sign-in needs a Client ID and Secret typed in Settings (the browser flow on desktop).
    /// Android signs in through Google Play services instead, with nothing to type.
    /// </summary>
    bool UsesClientCredentials => true;

    /// <summary>
    /// Whether the grant includes <c>drive.readonly</c>, needed to read the request files Claude creates.
    /// It's asked for only when the user turns Claude requests on: it's a restricted scope, so Google shows an
    /// "unverified app" screen for it, and everyone else signs in with <c>drive.file</c> alone and sees no warning.
    /// </summary>
    bool CanReadRequests => false;

    /// <summary>Asks Google for <c>drive.readonly</c> on top of the current grant (a consent screen).</summary>
    Task<SijilResult<bool>> RequestReadAccessAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(SijilResult.Failed<bool>("قراءة طلبات Claude مو مدعومة هون."));

    Task InitializeAsync();

    Task<SijilResult<string>> SignInAsync(CancellationToken cancellationToken = default);

    Task<SijilResult<string>> GetAccessTokenAsync(CancellationToken cancellationToken = default);

    Task SignOutAsync();
}

/// <summary>
/// OAuth 2.0 for installed apps with PKCE and a loopback redirect (RFC 8252):
/// the browser sends the code back to a one-shot listener on 127.0.0.1. Works the same on Windows, Mac and Android.
/// Scopes: <c>drive.file</c> to write Sijil's own files; <c>drive.readonly</c> only once the user turns Claude requests on.
/// </summary>
public sealed class GoogleAuth(
    HttpClient http,
    ISecureStore store,
    IBrowserLauncher browser,
    IDateTimeProvider dateTimeProvider,
    IOptionsMonitor<GoogleDriveOptions> options) : IGoogleAuth
{
    public const string DriveFileScope = "https://www.googleapis.com/auth/drive.file";
    public const string DriveReadOnlyScope = "https://www.googleapis.com/auth/drive.readonly";
    public const string BaseScopes = $"{DriveFileScope} openid email";

    /// <summary>Shown when the user signed in but left Drive unticked on Google's consent page.</summary>
    public const string MissingDriveConsent =
        "Google ما عطى سِجِل إذن الدرايف. سجّل دخول مرة تانية، وبصفحة Google أشّر على مربع «Google Drive» قبل ما تكمّل.";

    private const string AuthorizeEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";

    private const string RefreshTokenKey = "google.refresh_token";
    private const string EmailKey = "google.email";
    private const string ScopesKey = "google.scopes";

    private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private string? _refreshToken;
    private string _grantedScopes = string.Empty;
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpires;

    /// <inheritdoc/>
    public bool HasCredentials => _refreshToken is not null && options.CurrentValue.IsConfigured;

    /// <inheritdoc/>
    public string? AccountEmail { get; private set; }

    /// <inheritdoc/>
    public bool CanReadRequests => _refreshToken is not null && _grantedScopes.Contains(DriveReadOnlyScope, StringComparison.Ordinal);

    /// <inheritdoc/>
    public async Task InitializeAsync()
    {
        _refreshToken = await store.GetAsync(RefreshTokenKey);
        AccountEmail = await store.GetAsync(EmailKey);
        _grantedScopes = await store.GetAsync(ScopesKey) ?? string.Empty;
    }

    /// <inheritdoc/>
    public Task<SijilResult<string>> SignInAsync(CancellationToken cancellationToken = default)
        => AuthorizeAsync(CanReadRequests ? $"{BaseScopes} {DriveReadOnlyScope}" : BaseScopes, cancellationToken);

    /// <inheritdoc/>
    public async Task<SijilResult<bool>> RequestReadAccessAsync(CancellationToken cancellationToken = default)
    {
        var result = await AuthorizeAsync($"{BaseScopes} {DriveReadOnlyScope}", cancellationToken);
        if (result.IsFailed)
            return SijilResult.Failed<bool>(result.Message);

        return CanReadRequests
            ? true
            : SijilResult.Failed<bool>("ما انعطى إذن القراءة. لازم تأشّر عليه بصفحة Google.");
    }

    private async Task<SijilResult<string>> AuthorizeAsync(string scopes, CancellationToken cancellationToken)
    {
        var client = options.CurrentValue;
        if (!client.IsConfigured)
            return SijilResult.Failed<string>("ضيف Client ID وClient Secret تبع Google من الإعدادات أول.");

        var verifier = Pkce.CreateVerifier();
        var state = Pkce.CreateVerifier();

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var redirectUri = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = client.ClientId;
        query["redirect_uri"] = redirectUri;
        query["response_type"] = "code";
        query["scope"] = scopes;
        query["include_granted_scopes"] = "true";
        query["code_challenge"] = Pkce.Challenge(verifier);
        query["code_challenge_method"] = "S256";
        query["state"] = state;
        query["access_type"] = "offline";
        query["prompt"] = "consent";

        await browser.OpenAsync(new Uri($"{AuthorizeEndpoint}?{query}"));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(SignInTimeout);

        Dictionary<string, string> callback;
        try
        {
            callback = await ReceiveCallbackAsync(listener, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SijilResult.Failed<string>("تسجيل الدخول طوّل كتير. جرّب مرة تانية.");
        }

        if (callback.GetValueOrDefault("state") != state)
            return SijilResult.Failed<string>("رد تسجيل الدخول ما تطابق. جرّب مرة تانية.");

        if (callback.TryGetValue("error", out var error))
            return SijilResult.Failed<string>(error == "access_denied" ? "انلغى تسجيل الدخول." : $"Google رفض: {error}.");

        if (!callback.TryGetValue("code", out var code))
            return SijilResult.Failed<string>("Google ما رجّع رمز.");

        var tokens = await PostTokenAsync(new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = client.ClientId,
            ["client_secret"] = client.ClientSecret,
            ["redirect_uri"] = redirectUri,
            ["grant_type"] = "authorization_code",
            ["code_verifier"] = verifier,
        }, cancellationToken);

        if (tokens.IsFailed)
            return SijilResult.Failed<string>(tokens.Message);

        if (tokens.Value.Scope is { } grantedScope && !grantedScope.Contains(DriveFileScope, StringComparison.Ordinal))
            return SijilResult.Failed<string>(MissingDriveConsent);

        if (tokens.Value.RefreshToken is not { } refreshToken)
            return SijilResult.Failed<string>("Google ما عطى صلاحية الوصول الدائم.");

        _refreshToken = refreshToken;
        await store.SetAsync(RefreshTokenKey, refreshToken);

        AccountEmail = tokens.Value.Email ?? string.Empty;
        await store.SetAsync(EmailKey, AccountEmail);

        _grantedScopes = tokens.Value.Scope ?? scopes;
        await store.SetAsync(ScopesKey, _grantedScopes);

        return AccountEmail;
    }

    /// <inheritdoc/>
    public async Task<SijilResult<string>> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        await _refreshing.WaitAsync(cancellationToken);

        try
        {
            if (_accessToken is not null && dateTimeProvider.Now < _accessTokenExpires)
                return _accessToken;

            if (_refreshToken is null)
                return SijilResult.Failed<string>("مو مسجّل دخول على Google Drive.");

            var client = options.CurrentValue;
            var tokens = await PostTokenAsync(new Dictionary<string, string>
            {
                ["refresh_token"] = _refreshToken,
                ["client_id"] = client.ClientId,
                ["client_secret"] = client.ClientSecret,
                ["grant_type"] = "refresh_token",
            }, cancellationToken);

            if (tokens.IsFailed)
            {
                // A revoked or expired grant won't come back: ask the user to sign in again.
                if (tokens.Message.Contains("invalid_grant", StringComparison.Ordinal))
                    await ClearAsync();

                return SijilResult.Failed<string>(tokens.Message);
            }

            _accessToken = tokens.Value.AccessToken;
            _accessTokenExpires = dateTimeProvider.Now.AddSeconds(tokens.Value.ExpiresIn - 60);

            return _accessToken;
        }
        finally
        {
            _refreshing.Release();
        }
    }

    /// <inheritdoc/>
    public async Task SignOutAsync()
    {
        if (_refreshToken is { } token)
        {
            try
            {
                using var content = new FormUrlEncodedContent([new("token", token)]);
                await http.PostAsync(RevokeEndpoint, content);
            }
            catch (HttpRequestException)
            {
                // Offline: forgetting the token locally is what matters.
            }
        }

        await ClearAsync();
    }

    private Task ClearAsync()
    {
        _refreshToken = _accessToken = null;
        AccountEmail = null;
        _grantedScopes = string.Empty;
        store.Remove(RefreshTokenKey);
        store.Remove(EmailKey);
        store.Remove(ScopesKey);

        return Task.CompletedTask;
    }

    private async Task<SijilResult<TokenResponse>> PostTokenAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new FormUrlEncodedContent(form);
            using var response = await http.PostAsync(TokenEndpoint, content, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
                return SijilResult.Failed<TokenResponse>($"Google token error ({(int)response.StatusCode}): {json}");

            return TokenResponse.Parse(json);
        }
        catch (HttpRequestException exception)
        {
            return SijilResult.Failed<TokenResponse>(exception);
        }
    }

    /// <summary>
    /// Accepts the single redirect from the browser, answers with a short page, and returns the query parameters.
    /// </summary>
    internal static async Task<Dictionary<string, string>> ReceiveCallbackAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
        await using var stream = client.GetStream();

        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        var requestLine = await reader.ReadLineAsync(cancellationToken) ?? string.Empty;

        // "GET /?state=…&code=… HTTP/1.1"
        var target = requestLine.Split(' ') is [_, var path, ..] ? path : "/";
        var questionMark = target.IndexOf('?');
        var parameters = HttpUtility.ParseQueryString(questionMark >= 0 ? target[(questionMark + 1)..] : string.Empty);

        const string page = "<!doctype html><html lang=\"ar\" dir=\"rtl\"><meta charset=\"utf-8\"><body style=\"font-family:system-ui;padding:40px;background:#0E1316;color:#E8E4DA\"><h2>تمام، ارجع لسِجِل.</h2><p>فيك تسكّر هالصفحة.</p></body></html>";
        var body = Encoding.UTF8.GetBytes(page);
        var header = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");

        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(body, cancellationToken);

        return parameters.AllKeys
            .Where(k => k is not null)
            .ToDictionary(k => k!, k => parameters[k]!);
    }

    internal sealed record TokenResponse(string AccessToken, int ExpiresIn, string? RefreshToken, string? Email, string? Scope = null)
    {
        public static SijilResult<TokenResponse> Parse(string json)
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (!root.TryGetProperty("access_token", out var accessToken))
                return SijilResult.Failed<TokenResponse>("Google returned no access token.");

            var email = root.TryGetProperty("id_token", out var idToken) ? EmailFromIdToken(idToken.GetString()) : null;

            return new TokenResponse(
                accessToken.GetString()!,
                root.TryGetProperty("expires_in", out var expires) ? expires.GetInt32() : 3600,
                root.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() : null,
                email,
                root.TryGetProperty("scope", out var scope) ? scope.GetString() : null);
        }

        /// <summary>Reads the email claim for display only. The token came straight from Google over TLS.</summary>
        private static string? EmailFromIdToken(string? idToken)
        {
            if (idToken?.Split('.') is not [_, var payload, _])
                return null;

            try
            {
                using var claims = JsonDocument.Parse(Pkce.Base64UrlDecode(payload));
                return claims.RootElement.TryGetProperty("email", out var email) ? email.GetString() : null;
            }
            catch (Exception exception) when (exception is FormatException or JsonException)
            {
                return null;
            }
        }
    }
}

/// <summary>
/// Proof Key for Code Exchange (RFC 7636).
/// </summary>
internal static class Pkce
{
    public static string CreateVerifier()
        => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static string Challenge(string verifier)
        => Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] Base64UrlDecode(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '='));
    }
}
