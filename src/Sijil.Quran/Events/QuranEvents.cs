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
