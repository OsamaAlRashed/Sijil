using Sijil.Core.Results;
using Sijil.Quran.Models;

namespace Sijil.Quran.Abstractions;

/// <summary>
/// The khatma and the daily wird.
/// </summary>
public interface IWirdService
{
    Task<SijilResult<WirdProgress>> GetProgressAsync(DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>Starts a new khatma plan from <paramref name="startPage"/>.</summary>
    Task<SijilResult<KhatmaPlan>> PlanAsync(int pagesPerDay, int startPage = 1, CancellationToken cancellationToken = default);

    /// <summary>Logs reading from the next page up to <paramref name="toPage"/>.</summary>
    Task<SijilResult<WirdProgress>> ReadUntilAsync(int toPage, CancellationToken cancellationToken = default);

    /// <summary>
    /// "وقفت هون" at <paramref name="ayah"/>, ahead of or behind the current place: the pages before it count as read, its own page
    /// too when it's the page's last ayah (<paramref name="endsPage"/>), and it becomes the bookmark. Returns the id that takes it back.
    /// </summary>
    Task<SijilResult<WirdMark>> StopAtAsync(AyahText ayah, bool endsPage, CancellationToken cancellationToken = default);

    /// <summary>Every khatma, newest first: when each started and when it was finished (or where it stands).</summary>
    Task<IReadOnlyList<Khatma>> GetKhatmasAsync(CancellationToken cancellationToken = default);

    /// <summary>Takes back a mark made by mistake.</summary>
    Task<SijilResult<WirdProgress>> UndoAsync(Guid undoId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads the Quran text and the chosen tafsir from data bundled with the app (works offline).
/// </summary>
public interface IQuranTextSource
{
    Task<SijilResult<AyahText>> GetAyahAsync(AyahRef ayah, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AyahText>> GetPageAsync(int page, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SurahInfo>> GetSurahsAsync(CancellationToken cancellationToken = default);
}
