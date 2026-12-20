using Sijil.Core.Events;

namespace Sijil.Agenda.Tasks;

[SijilEvent("tasks.added")]
public sealed record TaskAdded(Guid TaskId, string Title, DateOnly Date, DateTimeOffset? Due) : ISijilEvent;

[SijilEvent("tasks.completed")]
public sealed record TaskCompleted(Guid TaskId) : ISijilEvent;

[SijilEvent("tasks.reopened")]
public sealed record TaskReopened(Guid TaskId) : ISijilEvent;

[SijilEvent("tasks.removed")]
public sealed record TaskRemoved(Guid TaskId) : ISijilEvent;

/// <summary>A task's wording or day changed.</summary>
[SijilEvent("tasks.edited")]
public sealed record TaskEdited(Guid TaskId, string Title, DateOnly Date, DateTimeOffset? Due) : ISijilEvent;
