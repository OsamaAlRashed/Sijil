using Sijil.Commands.Abstractions;
using Sijil.Commands.Events;
using Sijil.Commands.Models;
using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;

namespace Sijil.Commands.Services;

/// <inheritdoc/>
public sealed class ClaudeQueue(IEventStore store, ICommandService commands, IDateTimeProvider dateTimeProvider) : IClaudeQueue
{
    private static readonly EventQuery Stream = EventQuery.ForStream("commands");

    /// <summary>The last 5 hex digits of the id: short to read and type, unique enough for a handful of waiting commands.</summary>
    public static string CodeOf(Guid id) => id.ToString("N")[^5..];

    /// <inheritdoc/>
    public async Task<SijilResult<QueuedCommand>> QueueAsync(string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return SijilResult.Failed<QueuedCommand>("اكتب شي.");

        var queued = new CommandQueued(Guid.CreateVersion7(dateTimeProvider.Now), text.Trim());
        var appended = await store.AppendAsync(queued, cancellationToken);

        return appended.Map(_ => new QueuedCommand(queued.CommandId, CodeOf(queued.CommandId), queued.Text, dateTimeProvider.Now));
    }

    /// <inheritdoc/>
    public async Task<SijilResult<QueuedCommand>> QueueVoiceAsync(string transcript, string audioType, string audioData, CancellationToken cancellationToken = default)
    {
        if (!audioType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
            return SijilResult.Failed<QueuedCommand>("هاد مو تسجيل صوت.");

        var bytes = new byte[audioData.Length];
        if (!Convert.TryFromBase64String(audioData, bytes, out var length) || length == 0)
            return SijilResult.Failed<QueuedCommand>("التسجيل فاضي.");

        if (length > VoiceRecording.MaxBytes)
            return SijilResult.Failed<QueuedCommand>("التسجيل طويل كتير.");

        var now = dateTimeProvider.Now;
        var queued = new VoiceCommandQueued(Guid.CreateVersion7(now), (transcript ?? string.Empty).Trim(), audioType.ToLowerInvariant(), audioData);
        var appended = await store.AppendAsync(queued, cancellationToken);

        return appended.Map(_ => ToQueued(queued, now));
    }

    private static QueuedCommand ToQueued(VoiceCommandQueued v, DateTimeOffset at)
        => new(v.CommandId, CodeOf(v.CommandId), v.Text, at) { Voice = new VoiceRecording(v.AudioType, v.AudioData) };

    /// <inheritdoc/>
    public async Task<IReadOnlyList<QueuedCommand>> GetPendingAsync(CancellationToken cancellationToken = default)
    {
        var events = await store.ReadEventsAsync(Stream, cancellationToken);
        var pending = new Dictionary<Guid, QueuedCommand>();

        foreach (var recorded in events)
        {
            switch (recorded.Event)
            {
                case CommandQueued q:
                    pending[q.CommandId] = new QueuedCommand(q.CommandId, CodeOf(q.CommandId), q.Text, recorded.Envelope.OccurredAt);
                    break;
                case VoiceCommandQueued v:
                    pending[v.CommandId] = ToQueued(v, recorded.Envelope.OccurredAt);
                    break;
                case CommandResolved r:
                    pending.Remove(r.CommandId);
                    break;
            }
        }

        return pending.Values.OrderBy(q => q.QueuedAt).ToList();
    }

    /// <inheritdoc/>
    public async Task<SijilResult<CommandOutcome>> ResolveAsync(string code, string command, CancellationToken cancellationToken = default)
    {
        var queued = (await GetPendingAsync(cancellationToken))
            .FirstOrDefault(q => string.Equals(q.Code, code.TrimStart('#'), StringComparison.OrdinalIgnoreCase));

        if (queued is null)
            return SijilResult.Failed<CommandOutcome>("ما في أمر بانتظار Claude بهالرمز.");

        var outcome = await commands.ExecuteAsync(command, cancellationToken);
        if (outcome.IsFailed)
            return outcome;

        await store.AppendAsync(new CommandResolved(queued.Id, command.Trim()), cancellationToken);
        return outcome;
    }

    /// <inheritdoc/>
    public async Task<SijilResult<bool>> DismissAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if ((await GetPendingAsync(cancellationToken)).All(q => q.Id != id))
            return true;

        var appended = await store.AppendAsync(new CommandResolved(id, null), cancellationToken);
        return appended.Map(_ => true);
    }
}
