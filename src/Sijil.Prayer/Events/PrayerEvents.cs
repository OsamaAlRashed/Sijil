using Sijil.Core.Events;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;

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

/// <summary>A sunnah prayer (راتبة or witr) prayed. No reminders: it's only recorded.</summary>
[SijilEvent("prayer.sunnah_marked")]
public sealed record SunnahMarked(DateOnly Date, SunnahPrayer Sunnah) : ISijilEvent;

[SijilEvent("prayer.sunnah_unmarked")]
public sealed record SunnahUnmarked(DateOnly Date, SunnahPrayer Sunnah) : ISijilEvent;
