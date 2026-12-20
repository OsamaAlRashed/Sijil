using Sijil.Core.Results;
using Sijil.Prayer.Models;

namespace Sijil.Prayer.Abstractions;

/// <summary>The sunnah prayers: ticked or not, and how they went over time. No reminders.</summary>
public interface ISunnahService
{
    Task<IReadOnlySet<SunnahPrayer>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>Ticks it if it isn't, unticks it if it is. Returns whether it's now ticked.</summary>
    Task<SijilResult<bool>> ToggleAsync(DateOnly date, SunnahPrayer sunnah, CancellationToken cancellationToken = default);

    /// <summary>From <paramref name="from"/> to <paramref name="to"/>, both included.</summary>
    Task<SunnahStats> GetStatsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}
