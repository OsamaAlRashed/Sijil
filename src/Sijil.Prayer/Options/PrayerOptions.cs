using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;

namespace Sijil.Prayer.Options;

/// <summary>
/// The user's prayer settings. Every value here is editable from the Settings screen.
/// </summary>
public sealed class PrayerOptions
{
    public GeoLocation Location { get; set; } = GeoLocation.Dubai;

    public CalculationMethod Method { get; set; } = CalculationMethod.Dubai;

    public AsrMethod Asr { get; set; } = AsrMethod.Standard;

    /// <summary>
    /// Minutes to add to (or subtract from) a computed time, to match the local mosque's timetable exactly.
    /// </summary>
    public Dictionary<PrayerName, int> MinuteAdjustments { get; set; } = [];

    public ReminderStyle ReminderStyle { get; set; } = ReminderStyle.Balanced;

    /// <summary>The gentle nudge comes this long after the adhan.</summary>
    public TimeSpan GentleReminderAfter { get; set; } = TimeSpan.FromMinutes(25);

    /// <summary>The final reminder comes this long before the prayer's time ends.</summary>
    public TimeSpan FinalReminderBefore { get; set; } = TimeSpan.FromMinutes(40);

    /// <summary>For Fajr, the final reminder comes this long before sunrise.</summary>
    public TimeSpan FajrFinalReminderBeforeSunrise { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>Two reminders closer than this are merged: only the more insistent one is kept.</summary>
    public TimeSpan MinimumGapBetweenReminders { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>In reports, a prayer marked later than this after the adhan counts as late.</summary>
    public TimeSpan LateAfter { get; set; } = TimeSpan.FromMinutes(20);
}
