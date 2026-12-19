using Sijil.Core.Results;
using Sijil.Reports.Models;

namespace Sijil.Reports.Abstractions;

/// <summary>
/// Builds reports from the other modules. Reads only: a report never writes to the log.
/// </summary>
public interface IReportService
{
    Task<SijilResult<DailyReport>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>The reports of every day from <paramref name="from"/> to <paramref name="to"/>, inclusive.</summary>
    Task<SijilResult<IReadOnlyList<DailyReport>>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Consecutive days, ending on <paramref name="lastDay"/>, with all five prayers marked.</summary>
    Task<int> GetPrayerStreakAsync(DateOnly lastDay, CancellationToken cancellationToken = default);
}
