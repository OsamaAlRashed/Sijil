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
