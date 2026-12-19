namespace Sijil.Agenda.Tasks;

/// <summary>
/// A small to-do for a day, optionally with a deadline ("قبل المغرب").
/// </summary>
public sealed record TodoItem(
    Guid Id,
    string Title,
    DateOnly Date,
    DateTimeOffset? Due,
    bool IsDone,
    DateTimeOffset? CompletedAt)
{
    /// <summary>Not done, and either its deadline passed or its day is over.</summary>
    public bool IsOverdue(DateTimeOffset now, DateOnly today)
        => !IsDone && (Due < now || Date < today);
}
