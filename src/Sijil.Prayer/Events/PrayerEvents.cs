using Sijil.Core.Events;
using Sijil.Prayer.Enums;

namespace Sijil.Prayer.Events;

/// <summary>The user marked a prayer as prayed.</summary>
[SijilEvent("prayer.marked")]
public sealed record PrayerMarked(DateOnly Date, PrayerName Prayer, DateTimeOffset PrayedAt) : ISijilEvent;

/// <summary>The user undid a mark (tapped "Done" by mistake).</summary>
[SijilEvent("prayer.unmarked")]
public sealed record PrayerUnmarked(DateOnly Date, PrayerName Prayer) : ISijilEvent;

/// <summary>The user asked to be reminded again later.</summary>
[SijilEvent("prayer.snoozed")]
public sealed record PrayerSnoozed(DateOnly Date, PrayerName Prayer, DateTimeOffset Until) : ISijilEvent;
