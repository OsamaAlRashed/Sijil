using Sijil.Core.Events;

namespace Sijil.Quran.Events;

/// <summary>The user started (or changed) a khatma plan.</summary>
[SijilEvent("quran.khatma_planned")]
public sealed record KhatmaPlanned(int PagesPerDay, int StartPage, DateOnly StartedOn) : ISijilEvent;

/// <summary>The user read a range of pages.</summary>
[SijilEvent("quran.wird_read")]
public sealed record WirdRead(DateOnly Date, int FromPage, int ToPage) : ISijilEvent
{
    public int Pages => ToPage - FromPage + 1;
}

/// <summary>
/// "وقفت هون" at one ayah. <paramref name="ThroughPage"/> is the last page read to its end (the ayah's page when the
/// ayah ends it, the page before otherwise); <paramref name="FromPage"/> is where reading picked up, for today's count.
/// </summary>
[SijilEvent("quran.stopped_at")]
public sealed record WirdStoppedAt(DateOnly Date, int Surah, int Ayah, int Page, int FromPage, int ThroughPage) : ISijilEvent
{
    public int Pages => Math.Max(0, ThroughPage - FromPage + 1);
}

/// <summary>Takes back a reading mark (a mis-tap): <paramref name="EventId"/> is the stop or read being undone.</summary>
[SijilEvent("quran.mark_undone")]
public sealed record WirdMarkUndone(Guid EventId) : ISijilEvent;
