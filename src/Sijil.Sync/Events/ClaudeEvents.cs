using Sijil.Core.Events;

namespace Sijil.Sync.Events;

/// <summary>
/// A request file from Claude was acted on. Sijil can't delete Claude's files, so this event is what stops
/// the same file being handled twice, on this device or any other.
/// </summary>
[SijilEvent("claude.request.handled")]
public sealed record ClaudeRequestHandled(string FileId, string Name, int Items) : ISijilEvent;
