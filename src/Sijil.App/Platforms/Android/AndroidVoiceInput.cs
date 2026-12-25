using Android.Content;
using Android.Media;
using Android.OS;
using Android.Speech;
using Sijil.App.Services;

namespace Sijil.App.Droid;

/// <summary>
/// Spoken commands, recognised in the app with Android's <see cref="SpeechRecognizer"/> (no outside screen, so errors and
/// the words as they come show on the page).
/// <para>
/// On Android 13+ it first tries the on-device recogniser fed from our own microphone recording
/// (<c>EXTRA_AUDIO_SOURCE</c>), which gives the words and keeps the recording. If that isn't available (no Arabic pack on
/// the phone, or the recogniser can't take our audio), it falls back to the regular recogniser: words only.
/// </para>
/// </summary>
internal sealed class AndroidVoiceInput : IVoiceInput
{
    /// <summary>Levantine Arabic: the closest the speech service offers to Syrian.</summary>
    private const string Language = "ar-JO";

    private const int SampleRate = 16000;
    private static readonly TimeSpan MaxLength = TimeSpan.FromSeconds(90);

    // SpeechRecognizer error codes (android.speech.SpeechRecognizer.ERROR_*).
    private const int ErrorNetworkTimeout = 1, ErrorNetwork = 2, ErrorAudio = 3, ErrorServer = 4, ErrorClient = 5,
        ErrorSpeechTimeout = 6, ErrorNoMatch = 7, ErrorBusy = 8, ErrorPermissions = 9, ErrorTooManyRequests = 10,
        ErrorServerDisconnected = 11, ErrorLanguageNotSupported = 12, ErrorLanguageUnavailable = 13;

    private Session? _session;
    private MediaPlayer? _player;

    private static Context AppContext => Android.App.Application.Context;

    public bool IsSupported
    {
        get
        {
            try { return SpeechRecognizer.IsRecognitionAvailable(AppContext); }
            catch (Exception) { return false; }
        }
    }

    public bool CanPlay => true;

    public async Task<VoiceInputResult?> ListenAsync(IProgress<string>? partial = null)
    {
        Cancel();

        var permission = await MainThread.InvokeOnMainThreadAsync<PermissionStatus>(() => Permissions.RequestAsync<Permissions.Microphone>());
        if (permission != PermissionStatus.Granted)
            return Failed("لازم تسمح لسِجِل بالمايك مشان يسمعك (من إعدادات التطبيق بالموبايل).");

        if (OperatingSystem.IsAndroidVersionAtLeast(33) && SpeechRecognizer.IsOnDeviceRecognitionAvailable(AppContext)
            && await HasArabicOnDeviceAsync())
        {
            var withAudio = await RunAsync(onDevice: true, recordAudio: true, partial);
            if (withAudio.Error is not (ErrorClient or ErrorLanguageNotSupported or ErrorLanguageUnavailable or ErrorAudio or ErrorServerDisconnected))
                return withAudio.Result;
        }

        return (await RunAsync(onDevice: false, recordAudio: false, partial)).Result;
    }

    /// <summary>
    /// Whether the phone's on-device recogniser has Arabic installed. Without it, it would hear Arabic as another language,
    /// so we go straight to the regular recogniser (and ask the phone to fetch the Arabic pack for next time).
    /// </summary>
    private static async Task<bool> HasArabicOnDeviceAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            return false;

        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        SpeechRecognizer? recognizer = null;

        try
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                recognizer = SpeechRecognizer.CreateOnDeviceSpeechRecognizer(AppContext);
                var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);
                intent.PutExtra(RecognizerIntent.ExtraLanguage, Language);
                recognizer.CheckRecognitionSupport(intent, AppContext.MainExecutor!, new SupportCallback(answer, recognizer, intent));
            });

            return await answer.Task.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            MainThread.BeginInvokeOnMainThread(() => { try { recognizer?.Destroy(); } catch (Exception) { } });
        }
    }

    private sealed class SupportCallback(TaskCompletionSource<bool> answer, SpeechRecognizer recognizer, Intent intent)
        : Java.Lang.Object, IRecognitionSupportCallback
    {
        public void OnSupportResult(RecognitionSupport recognitionSupport)
        {
            var installed = recognitionSupport.InstalledOnDeviceLanguages ?? [];
            var hasArabic = installed.Any(l => l.StartsWith("ar", StringComparison.OrdinalIgnoreCase));

            if (!hasArabic && OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                try { recognizer.TriggerModelDownload(intent); } catch (Exception) { }
            }

            answer.TrySetResult(hasArabic);
        }

        public void OnError(int error) => answer.TrySetResult(false);
    }

    public void Finish() => _session?.Finish();

    public void Cancel()
    {
        var session = Interlocked.Exchange(ref _session, null);
        session?.Cancel();
    }

    private async Task<(VoiceInputResult? Result, int? Error)> RunAsync(bool onDevice, bool recordAudio, IProgress<string>? partial)
    {
        var session = new Session(onDevice, recordAudio, partial);
        _session = session;

        try
        {
            await MainThread.InvokeOnMainThreadAsync(session.Start);
        }
        catch (Exception)
        {
            session.Cancel();
            return (null, ErrorClient);
        }

        var outcome = await session.Completion.Task;
        Interlocked.CompareExchange(ref _session, null, session);

        if (outcome.Cancelled)
            return (null, null);

        if (outcome.Error is { } error)
        {
            return (Failed(Describe(error)), error);
        }

        var audio = recordAudio ? session.TakeWav() : null;
        return (new VoiceInputResult(outcome.Text, audio is null ? null : "audio/wav", audio), null);
    }

    private static VoiceInputResult Failed(string message) => new("", null, null, message);

    private static string Describe(int error) => error switch
    {
        ErrorNoMatch or ErrorSpeechTimeout => "ما سمعت شي واضح. قرّب الموبايل واحكي كمان مرة.",
        ErrorNetwork or ErrorNetworkTimeout or ErrorServer or ErrorServerDisconnected => "تعرّف الصوت بدو إنترنت هلأ، والنت مو ماشي.",
        ErrorPermissions => "لازم تسمح لسِجِل بالمايك.",
        ErrorBusy or ErrorTooManyRequests => "تعرّف الصوت مشغول، جرّب بعد شوي.",
        ErrorLanguageNotSupported or ErrorLanguageUnavailable => "العربي مو منزّل بتعرّف الصوت بالموبايل. نزّلو من إعدادات Google ← الصوت.",
        ErrorAudio => "ما قدرت إفتح المايك.",
        _ => $"تعرّف الصوت ما زبط (رمز {error}).",
    };

    public async Task PlayAsync(string contentType, string base64)
    {
        Stop();
        var extension = contentType.Contains("wav", StringComparison.OrdinalIgnoreCase) ? ".wav"
            : contentType.Contains("amr", StringComparison.OrdinalIgnoreCase) ? ".amr" : ".m4a";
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

    private sealed record Outcome(string Text, int? Error, bool Cancelled);

    /// <summary>One listening: the recogniser, its listener and (optionally) our recording piped into it.</summary>
    private sealed class Session(bool onDevice, bool recordAudio, IProgress<string>? partial)
    {
        private readonly MemoryStream _pcm = new();
        private SpeechRecognizer? _recognizer;
        private AudioRecord? _recorder;
        private ParcelFileDescriptor? _writeEnd;
        private volatile bool _recording;
        private string _lastPartial = "";

        public TaskCompletionSource<Outcome> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Runs on the main thread (SpeechRecognizer requires it).</summary>
        public void Start()
        {
            _recognizer = onDevice && OperatingSystem.IsAndroidVersionAtLeast(31)
                ? SpeechRecognizer.CreateOnDeviceSpeechRecognizer(AppContext)
                : SpeechRecognizer.CreateSpeechRecognizer(AppContext);
            _recognizer.SetRecognitionListener(new Listener(this));

            var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);
            intent.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
            intent.PutExtra(RecognizerIntent.ExtraLanguage, Language);
            intent.PutExtra(RecognizerIntent.ExtraLanguagePreference, Language);
            intent.PutExtra(RecognizerIntent.ExtraPartialResults, true);
            intent.PutExtra(RecognizerIntent.ExtraMaxResults, 1);
            intent.PutExtra(RecognizerIntent.ExtraCallingPackage, AppContext.PackageName);

            if (recordAudio)
                StartRecording(intent);

            _recognizer.StartListening(intent);
        }

        /// <summary>Our own microphone capture, written both into the recogniser's pipe and into the saved recording.</summary>
        private void StartRecording(Intent intent)
        {
            var minBuffer = AudioRecord.GetMinBufferSize(SampleRate, ChannelIn.Mono, Encoding.Pcm16bit);
            _recorder = new AudioRecord(AudioSource.VoiceRecognition, SampleRate, ChannelIn.Mono, Encoding.Pcm16bit, Math.Max(minBuffer, SampleRate));

            var pipe = ParcelFileDescriptor.CreatePipe()!;
            _writeEnd = pipe[1];
            intent.PutExtra("android.speech.extra.AUDIO_SOURCE", pipe[0]);
            intent.PutExtra("android.speech.extra.AUDIO_SOURCE_CHANNEL_COUNT", 1);
            intent.PutExtra("android.speech.extra.AUDIO_SOURCE_ENCODING", (int)Encoding.Pcm16bit);
            intent.PutExtra("android.speech.extra.AUDIO_SOURCE_SAMPLING_RATE", SampleRate);

            _recorder.StartRecording();
            _recording = true;
            var output = new ParcelFileDescriptor.AutoCloseOutputStream(_writeEnd);

            _ = Task.Run(() =>
            {
                var buffer = new byte[SampleRate / 5]; // 50 ms of 16-bit mono
                var started = DateTime.UtcNow;
                try
                {
                    while (_recording && DateTime.UtcNow - started < MaxLength)
                    {
                        var read = _recorder.Read(buffer, 0, buffer.Length);
                        if (read <= 0)
                            continue;

                        lock (_pcm)
                            _pcm.Write(buffer, 0, read);
                        output.Write(buffer, 0, read);
                    }
                }
                catch (Exception)
                {
                    // The recogniser closed its end: it has what it needs.
                }
                finally
                {
                    try { output.Close(); } catch (Exception) { }
                }
            });
        }

        public void Finish() => MainThread.BeginInvokeOnMainThread(() =>
        {
            StopRecording();
            try { _recognizer?.StopListening(); } catch (Exception) { }
        });

        public void Cancel()
        {
            Complete(new Outcome("", null, Cancelled: true));
            MainThread.BeginInvokeOnMainThread(() => { try { _recognizer?.Cancel(); } catch (Exception) { } });
        }

        public void OnPartial(string text)
        {
            if (text.Length == 0 || text == _lastPartial)
                return;

            _lastPartial = text;
            partial?.Report(text);
        }

        public void Complete(Outcome outcome)
        {
            if (!Completion.TrySetResult(outcome))
                return;

            StopRecording();
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try { _recognizer?.Destroy(); } catch (Exception) { }
                _recognizer = null;
            });
        }

        private void StopRecording()
        {
            if (!_recording)
                return;

            _recording = false;
            try { _recorder?.Stop(); _recorder?.Release(); } catch (Exception) { }
            _recorder = null;
        }

        /// <summary>The recording as a WAV file (plays anywhere), or null when there's barely anything.</summary>
        public byte[]? TakeWav()
        {
            byte[] pcm;
            lock (_pcm)
                pcm = _pcm.ToArray();

            if (pcm.Length < SampleRate) // under half a second
                return null;

            using var wav = new MemoryStream(44 + pcm.Length);
            using var w = new BinaryWriter(wav);
            w.Write("RIFF"u8);
            w.Write(36 + pcm.Length);
            w.Write("WAVEfmt "u8);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(SampleRate);
            w.Write(SampleRate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(pcm.Length);
            w.Write(pcm);
            w.Flush();
            return wav.ToArray();
        }

        public string LastPartial => _lastPartial;
    }

    private sealed class Listener(Session session) : Java.Lang.Object, IRecognitionListener
    {
        public void OnResults(Bundle? results)
        {
            var text = First(results);
            session.Complete(new Outcome(text.Length > 0 ? text : session.LastPartial, null, false));
        }

        public void OnPartialResults(Bundle? partialResults) => session.OnPartial(First(partialResults));

        public void OnError([Android.Runtime.GeneratedEnum] SpeechRecognizerError error)
        {
            // Stopped by hand after some words came through: keep those rather than failing.
            var code = (int)error;
            if (session.LastPartial.Length > 0 && code is ErrorNoMatch or ErrorSpeechTimeout or ErrorClient)
                session.Complete(new Outcome(session.LastPartial, null, false));
            else
                session.Complete(new Outcome("", code, false));
        }

        public void OnBeginningOfSpeech() { }

        public void OnBufferReceived(byte[]? buffer) { }

        public void OnEndOfSpeech() { }

        public void OnEvent(int eventType, Bundle? @params) { }

        public void OnReadyForSpeech(Bundle? @params) { }

        public void OnRmsChanged(float rmsdB) { }

        private static string First(Bundle? bundle)
            => bundle?.GetStringArrayList(SpeechRecognizer.ResultsRecognition)?.FirstOrDefault()?.Trim() ?? "";
    }
}
