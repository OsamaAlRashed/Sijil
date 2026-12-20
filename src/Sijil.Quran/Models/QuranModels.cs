using Sijil.Core.Results;

namespace Sijil.Quran.Models;

/// <summary>
/// A reference to one ayah, e.g. Al-Baqarah 286 is (2, 286).
/// </summary>
public sealed record AyahRef(int Surah, int Ayah)
{
    public static SijilResult<AyahRef> Create(int surah, int ayah)
    {
        if (surah is < 1 or > Mushaf.SurahCount)
            return SijilResult.Failed<AyahRef>($"Surah must be between 1 and {Mushaf.SurahCount}.");

        if (ayah < 1)
            return SijilResult.Failed<AyahRef>("Ayah must be positive.");

        return new AyahRef(surah, ayah);
    }

    public override string ToString() => $"{Surah}:{Ayah}";
}

/// <summary>
/// Constants of the Madinah mushaf the page numbers refer to.
/// </summary>
public static class Mushaf
{
    public const int PageCount = 604;
    public const int SurahCount = 114;
}

/// <summary>
/// The user's khatma plan: how many pages a day, from which page, since when.
/// </summary>
public sealed record KhatmaPlan(int PagesPerDay, int StartPage, DateOnly StartedOn)
{
    public static KhatmaPlan Default(DateOnly today) => new(4, 1, today);

    /// <summary>Days needed to finish from <paramref name="nextPage"/> at this pace.</summary>
    public int DaysToFinish(int nextPage)
        => (int)Math.Ceiling(Math.Max(0, Mushaf.PageCount - nextPage + 1) / (double)PagesPerDay);
}

/// <summary>
/// Where the user is in the khatma, and today's portion.
/// </summary>
public sealed record WirdProgress(
    KhatmaPlan Plan,
    int NextPage,
    int PagesReadToday,
    int DaysRemaining)
{
    /// <summary>The ayah the user stopped at, when it's inside a page they haven't finished (where to pick up).</summary>
    public AyahRef? Bookmark { get; init; }

    /// <summary>The page the bookmark is on, or <see cref="NextPage"/>: where reading resumes.</summary>
    public int ResumePage { get; init; }

    /// <summary>The last page of today's portion: where today started plus the pages a day, minus one.</summary>
    public int TodayEndPage => Math.Min(Mushaf.PageCount, NextPage - PagesReadToday + Plan.PagesPerDay - 1);

    public int PagesReadInKhatma => NextPage - Plan.StartPage;

    public bool IsTodayDone => PagesReadToday >= Plan.PagesPerDay;

    public bool IsKhatmaComplete => NextPage > Mushaf.PageCount;

    public double Percent => Math.Round(100.0 * (NextPage - 1) / Mushaf.PageCount, 1);
}

/// <summary>A reading mark that was just recorded, with the id that takes it back.</summary>
public sealed record WirdMark(WirdProgress Progress, Guid UndoId);

/// <summary>
/// An ayah's text with its tafsir, from the bundled offline data.
/// </summary>
public sealed record AyahText(AyahRef Ref, string Text, string? Tafsir, int Page, int Juz);

/// <summary>
/// A surah's number, Arabic name and length.
/// </summary>
public sealed record SurahInfo(int Number, string Name, int AyahCount);

/// <summary>
/// One khatma: from the first reading after a fresh start (page 1, or the first plan) to reaching the end of the mushaf.
/// Plans changed along the way don't split it: only reading counts.
/// </summary>
public sealed record Khatma(int Number, int StartPage, DateOnly? StartedOn, DateOnly? FinishedOn, int ReachedPage)
{
    public bool IsFinished => FinishedOn is not null;

    /// <summary>Days from the first reading to the last, both counted.</summary>
    public int? Days => StartedOn is { } start && FinishedOn is { } end ? end.DayNumber - start.DayNumber + 1 : null;

    public int PagesRead => Math.Max(0, Math.Min(ReachedPage, Mushaf.PageCount + 1) - StartPage);
}
