using Sijil.Core.Events;

namespace Sijil.Commands.Events;

/// <summary>A command the parser couldn't fully read, left for Claude to understand.</summary>
[SijilEvent("commands.queued")]
public sealed record CommandQueued(Guid CommandId, string Text) : ISijilEvent;

/// <summary>Claude's reading of a queued command was carried out (<paramref name="As"/>), or the user dropped it (null).</summary>
[SijilEvent("commands.resolved")]
public sealed record CommandResolved(Guid CommandId, string? As) : ISijilEvent;
