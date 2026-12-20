using Android.App;
using Android.Content;
using Android.Gms.Auth.Api.Identity;
using Android.Gms.Common.Apis;
using Android.Runtime;
using System.Net.Http.Headers;
using System.Text.Json;
using Sijil.App.Services;
using Sijil.Core.Abstractions;
using Sijil.Core.Results;
using Sijil.Sync.GoogleDrive;
using GmsTask = Android.Gms.Tasks.Task;

namespace Sijil.App.Droid;

/// <summary>
/// Google sign-in on Android through Google Play services: a native account picker and consent sheet, nothing to type.
/// Google recognizes the app by its package name and signing certificate (an "Android" OAuth client in Google Cloud),
/// so no Client ID or Secret lives in the app. Play services keeps the grant; each access token is asked for silently.
/// Sign-in asks for <c>drive.file</c> only; <c>drive.readonly</c> is asked for when the user turns Claude requests on.
/// </summary>
internal sealed class PlayServicesGoogleAuth(HttpClient http, IKeyValueStore store, IDateTimeProvider clock) : IGoogleAuth
{
    public const int RequestCode = 4721;

    private const string AuthorizedKey = "google.android.authorized";
    private const string EmailKey = "google.android.email";
    private const string ReadRequestsKey = "google.android.readRequests";

    private static TaskCompletionSource<(Result Result, Intent? Data)>? s_pendingResolution;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpires;
    private bool _authorized;
    private bool _readRequests;

    public bool HasCredentials => _authorized;

    public string? AccountEmail { get; private set; }

    public bool UsesClientCredentials => false;

    public bool CanReadRequests => _authorized && _readRequests;

    public Task InitializeAsync()
    {
        _authorized = store.Get(AuthorizedKey, string.Empty) == "1";
        _readRequests = store.Get(ReadRequestsKey, string.Empty) == "1";
        AccountEmail = store.Get(EmailKey, string.Empty) is { Length: > 0 } email ? email : null;
        return Task.CompletedTask;
    }

    public async Task<SijilResult<string>> SignInAsync(CancellationToken cancellationToken = default)
    {
        var token = await AuthorizeAsync(interactive: true, _readRequests, cancellationToken);
        if (token.IsFailed)
            return SijilResult.Failed<string>(token.Message);

        _authorized = true;
        store.Set(AuthorizedKey, "1");

        AccountEmail = await FetchEmailAsync(token.Value, cancellationToken) ?? string.Empty;
        store.Set(EmailKey, AccountEmail);

        return AccountEmail;
    }

    public async Task<SijilResult<string>> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (!_authorized)
            return SijilResult.Failed<string>("مو مسجّل دخول على Google Drive.");

        if (_accessToken is not null && clock.Now < _accessTokenExpires)
            return _accessToken;

        return await AuthorizeAsync(interactive: false, _readRequests, cancellationToken);
    }

    public async Task<SijilResult<bool>> RequestReadAccessAsync(CancellationToken cancellationToken = default)
    {
        if (!_authorized)
            return SijilResult.Failed<bool>("سجّل دخول على Google أول.");

        var token = await AuthorizeAsync(interactive: true, withReadAccess: true, cancellationToken);
        if (token.IsFailed)
            return SijilResult.Failed<bool>(token.Message);

        _readRequests = true;
        store.Set(ReadRequestsKey, "1");
        return true;
    }

    public Task SignOutAsync()
    {
        _authorized = false;
        _readRequests = false;
        _accessToken = null;
        store.Set(ReadRequestsKey, string.Empty);
        AccountEmail = null;
        store.Set(AuthorizedKey, string.Empty);
        store.Set(EmailKey, string.Empty);

        // Play services keeps the grant until the user removes it from their Google account settings.
        return Task.CompletedTask;
    }

    /// <summary>Called by <see cref="MainActivity"/> when the consent sheet closes.</summary>
    public static void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode == RequestCode)
            s_pendingResolution?.TrySetResult((resultCode, data));
    }

    private async Task<SijilResult<string>> AuthorizeAsync(bool interactive, bool withReadAccess, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
            var client = activity is not null
                ? Identity.GetAuthorizationClient(activity)
                : Identity.GetAuthorizationClient(global::Android.App.Application.Context);

            // drive.file alone is non-sensitive: no warning. drive.readonly is added only for Claude requests.
            List<Scope> scopes = [new Scope(GoogleAuth.DriveFileScope), new Scope("email")];
            if (withReadAccess)
                scopes.Add(new Scope(GoogleAuth.DriveReadOnlyScope));

            var request = AuthorizationRequest.InvokeBuilder()
                .SetRequestedScopes(scopes)
                .Build();

            var result = (await AwaitAsync(client.Authorize(request))).JavaCast<AuthorizationResult>()!;

            if (result.HasResolution)
            {
                if (!interactive || activity is null || result.PendingIntent is null)
                    return SijilResult.Failed<string>("Google بدّو تأكيد من جديد. سجّل دخول من الإعدادات.");

                s_pendingResolution = new TaskCompletionSource<(Result, Intent?)>(TaskCreationOptions.RunContinuationsAsynchronously);

                await MainThread.InvokeOnMainThreadAsync(() =>
                    activity.StartIntentSenderForResult(result.PendingIntent.IntentSender, RequestCode, null, 0, 0, 0));

                var (resultCode, data) = await s_pendingResolution.Task.WaitAsync(cancellationToken);
                if (resultCode != Result.Ok || data is null)
                    return SijilResult.Failed<string>("انلغى تسجيل الدخول.");

                result = client.GetAuthorizationResultFromIntent(data);
            }

            if (string.IsNullOrEmpty(result.AccessToken))
                return SijilResult.Failed<string>("Google ما عطى صلاحية الوصول.");

            // Google's consent page lets people untick Drive and still continue: then the token can't touch Drive at all.
            var granted = result.GrantedScopes ?? [];
            if (!granted.Contains(GoogleAuth.DriveFileScope))
            {
                if (!interactive)
                {
                    _authorized = false;
                    store.Set(AuthorizedKey, string.Empty);
                }

                return SijilResult.Failed<string>(GoogleAuth.MissingDriveConsent);
            }

            _accessToken = result.AccessToken;
            _accessTokenExpires = clock.Now.AddMinutes(45);

            return _accessToken;
        }
        catch (ApiException exception)
        {
            return SijilResult.Failed<string>(Describe(exception));
        }
        catch (Java.Lang.Exception exception)
        {
            return SijilResult.Failed<string>($"ما زبط تسجيل الدخول: {exception.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string?> FetchEmailAsync(string accessToken, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/drive/v3/about?fields=user(emailAddress)");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return json.RootElement.GetProperty("user").GetProperty("emailAddress").GetString();
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or KeyNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// The common one: code 10 (DEVELOPER_ERROR) means Google Cloud has no Android client for this package and certificate.
    /// </summary>
    private static string Describe(ApiException exception) => exception.StatusCode switch
    {
        10 => "Google ما عرف التطبيق. تأكد إنو عامل OAuth client من نوع Android باسم الحزمة والـ SHA-1 الصح (شوف README).",
        7 => "ما في إنترنت.",
        16 => "انلغى تسجيل الدخول.",
        _ => $"ما زبط تسجيل الدخول (رمز {exception.StatusCode}).",
    };

    private static Task<Java.Lang.Object?> AwaitAsync(GmsTask task)
    {
        var listener = new TaskListener();
        task.AddOnSuccessListener(listener);
        task.AddOnFailureListener(listener);
        return listener.Completion.Task;
    }

    private sealed class TaskListener : Java.Lang.Object, global::Android.Gms.Tasks.IOnSuccessListener, global::Android.Gms.Tasks.IOnFailureListener
    {
        public TaskCompletionSource<Java.Lang.Object?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnSuccess(Java.Lang.Object? result) => Completion.TrySetResult(result);

        public void OnFailure(Java.Lang.Exception e) => Completion.TrySetException(e);
    }
}
