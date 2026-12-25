using Android.App;
using Android.Content;
using Android.Media;
using Android.Speech;
using Sijil.App.Services;

namespace Sijil.App.Droid;

/// <summary>
/// Spoken commands through the phone's speech screen (Google). It needs no microphone permission of our own:
/// the speech app records, and with <c>GET_AUDIO</c> it hands the recording back along with the words.
/// </summary>
internal sealed class AndroidVoiceInput : IVoiceInput
{
    public const int RequestCode = 4722;

    /// <summary>Levantine Arabic: the closest the speech service offers to Syrian.</summary>
    private const string Language = "ar-JO";

    private static TaskCompletionSource<(Result Result, Intent? Data)>? s_pending;

    private MediaPlayer? _player;

    public bool IsSupported
    {
        get
        {
            try { return SpeechRecognizer.IsRecognitionAvailable(Android.App.Application.Context); }
            catch (Exception) { return false; }
        }
    }

    public bool CanPlay => true;

    public static void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode == RequestCode)
            s_pending?.TrySetResult((resultCode, data));
    }

    public async Task<VoiceInputResult?> ListenAsync()
    {
        var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        if (activity is null)
            return new VoiceInputResult("", null, null, "التطبيق مو قدامك.");

        var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);
        intent.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
        intent.PutExtra(RecognizerIntent.ExtraLanguage, Language);
        intent.PutExtra(RecognizerIntent.ExtraLanguagePreference, Language);
        intent.PutExtra(RecognizerIntent.ExtraPrompt, "قول الأمر…");
        intent.PutExtra(RecognizerIntent.ExtraMaxResults, 1);
        intent.PutExtra("android.speech.extra.GET_AUDIO_FORMAT", "audio/AMR");
        intent.PutExtra("android.speech.extra.GET_AUDIO", true);

        s_pending = new TaskCompletionSource<(Result, Intent?)>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            await MainThread.InvokeOnMainThreadAsync(() => activity.StartActivityForResult(intent, RequestCode));
        }
        catch (ActivityNotFoundException)
        {
            return new VoiceInputResult("", null, null, "ما في تطبيق تعرّف صوت عالموبايل (تطبيق Google).");
        }

        var (result, data) = await s_pending.Task;
        if (result != Result.Ok || data is null)
            return null;

        var transcript = data.GetStringArrayListExtra(RecognizerIntent.ExtraResults)?.FirstOrDefault() ?? "";
        var (type, audio) = await ReadAudioAsync(data.Data);
        return new VoiceInputResult(transcript, type, audio);
    }

    private static async Task<(string? Type, byte[]? Audio)> ReadAudioAsync(Android.Net.Uri? uri)
    {
        if (uri is null || Android.App.Application.Context.ContentResolver is not { } resolver)
            return (null, null);

        try
        {
            await using var input = resolver.OpenInputStream(uri);
            if (input is null)
                return (null, null);

            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            var type = resolver.GetType(uri);
            return (type is not null && type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ? type : "audio/amr", buffer.ToArray());
        }
        catch (Exception)
        {
            // The speech app didn't share the recording: the words alone still go through.
            return (null, null);
        }
    }

    public async Task PlayAsync(string contentType, string base64)
    {
        Stop();
        var extension = contentType.Contains("amr", StringComparison.OrdinalIgnoreCase) ? ".amr" : contentType.Contains("mp4") || contentType.Contains("m4a") ? ".m4a" : ".audio";
        var path = Path.Combine(FileSystem.CacheDirectory, "sijil-voice" + extension);
        await File.WriteAllBytesAsync(path, Convert.FromBase64String(base64));

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            _player = new MediaPlayer();
            _player.SetDataSource(path);
            _player.Prepare();
            _player.Start();
        });
    }

    public void Stop()
    {
        if (_player is null)
            return;

        try { _player.Stop(); } catch (Java.Lang.IllegalStateException) { }
        _player.Release();
        _player = null;
    }
}
