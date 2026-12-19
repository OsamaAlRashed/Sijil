namespace Sijil.Prayer.Enums;

/// <summary>
/// How insistent a reminder is. Each level only fires if the prayer is still not marked.
/// </summary>
public enum ReminderLevel
{
    /// <summary>At the adhan: a quiet notification, once.</summary>
    AtAdhan = 1,

    /// <summary>Some minutes later: a silent nudge with a "Done" action.</summary>
    Gentle = 2,

    /// <summary>Before the prayer's time runs out: clearer, with sound.</summary>
    Final = 3,

    /// <summary>The user tapped "remind me later".</summary>
    Snoozed = 4,
}
