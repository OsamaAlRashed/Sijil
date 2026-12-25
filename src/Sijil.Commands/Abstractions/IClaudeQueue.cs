using Sijil.Commands.Models;
using Sijil.Core.Results;

namespace Sijil.Commands.Abstractions;

/// <summary>A command waiting for Claude. <see cref="Code"/> is how Claude refers to it ("#3f9a2").</summary>
public sealed record QueuedCommand(Guid Id, string Code, string Text, DateTimeOffset QueuedAt)
{
    /// <summary>The recording, when the command was spoken.</summary>
    public VoiceRecording? Voice { get; init; }

    public bool IsVoice => Voice is not null;
}

/// <summary>A spoken command's audio, base64 in <see cref="Data"/>.</summary>
public sealed record VoiceRecording(string ContentType, string Data)
{
    /// <summary>Largest recording kept (a couple of minutes of phone-quality speech).</summary>
    public const int MaxBytes = 4 * 1024 * 1024;

    public string DataUrl => $"data:{ContentType};base64,{Data}";
}

/// <summary>
/// Commands the parser couldn't fully read. Sijil lists them in <c>claude/today.md</c>; Claude (in a chat, or Duet on its
/// rounds) sends back the corrected command as a request line starting with the code: <c>#3f9a2 ذكرني بالدوا 3 مرات باليوم</c>.
/// </summary>
public interface IClaudeQueue
{
    Task<SijilResult<QueuedCommand>> QueueAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>
    /// Leaves a spoken command for Claude: what the phone heard (<paramref name="transcript"/>, may be empty) and the recording.
    /// </summary>
    Task<SijilResult<QueuedCommand>> QueueVoiceAsync(string transcript, string audioType, string audioData, CancellationToken cancellationToken = default);

    /// <summary>Waiting ones, oldest first.</summary>
    Task<IReadOnlyList<QueuedCommand>> GetPendingAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs Claude's corrected <paramref name="command"/> for the queued one with <paramref name="code"/>.</summary>
    Task<SijilResult<CommandOutcome>> ResolveAsync(string code, string command, CancellationToken cancellationToken = default);

    Task<SijilResult<bool>> DismissAsync(Guid id, CancellationToken cancellationToken = default);
}
