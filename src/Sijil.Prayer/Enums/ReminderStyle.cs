namespace Sijil.Prayer.Enums;

/// <summary>
/// The reminder style the user picked during onboarding.
/// </summary>
public enum ReminderStyle
{
    /// <summary>Only the notification at the adhan.</summary>
    Calm = 1,

    /// <summary>At the adhan, a gentle nudge, and a final reminder with sound.</summary>
    Balanced = 2,

    /// <summary>Like <see cref="Balanced"/>, but the final reminder stays until the prayer is marked.</summary>
    Firm = 3,
}
