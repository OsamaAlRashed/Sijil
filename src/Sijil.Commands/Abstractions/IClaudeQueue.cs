using Sijil.Commands.Models;
using Sijil.Core.Results;

namespace Sijil.Commands.Abstractions;

/// <summary>A command waiting for Claude. <see cref="Code"/> is how Claude refers to it ("#3f9a2").</summary>
public sealed record QueuedCommand(Guid Id, string Code, string Text, DateTimeOffset QueuedAt);

/// <summary>
/// Commands the parser couldn't fully read. Sijil lists them in <c>claude/today.md</c>; Claude (in a chat, or Duet on its
/// rounds) sends back the corrected command as a request line starting with the code: <c>#3f9a2 ذكرني بالدوا 3 مرات باليوم</c>.
/// </summary>
public interface IClaudeQueue
{
    Task<SijilResult<QueuedCommand>> QueueAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>Waiting ones, oldest first.</summary>
    Task<IReadOnlyList<QueuedCommand>> GetPendingAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs Claude's corrected <paramref name="command"/> for the queued one with <paramref name="code"/>.</summary>
    Task<SijilResult<CommandOutcome>> ResolveAsync(string code, string command, CancellationToken cancellationToken = default);

    Task<SijilResult<bool>> DismissAsync(Guid id, CancellationToken cancellationToken = default);
}
