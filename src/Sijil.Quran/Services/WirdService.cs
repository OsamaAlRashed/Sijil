using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;
using Sijil.Quran.Abstractions;
using Sijil.Quran.Events;
using Sijil.Quran.Models;

namespace Sijil.Quran.Services;

/// <inheritdoc/>
public sealed class WirdService(IEventStore store, IDateTimeProvider dateTimeProvider) : IWirdService
{
    private static readonly EventQuery QuranStream = EventQuery.ForStream("quran");

    /// <inheritdoc/>
    public async Task<SijilResult<WirdProgress>> GetProgressAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var plans = await store.ReadAsync<KhatmaPlanned>(QuranStream, cancellationToken);
        var reads = await store.ReadAsync<WirdRead>(QuranStream, cancellationToken);

        var latestPlan = plans.LastOrDefault();
        var plan = latestPlan is null
            ? KhatmaPlan.Default(dateTimeProvider.Today)
            : new KhatmaPlan(latestPlan.Event.PagesPerDay, latestPlan.Event.StartPage, latestPlan.Event.StartedOn);

        // Only reading done since the current plan started counts toward this khatma.
        var khatmaReads = reads
            .Where(r => latestPlan is null || r.Envelope.OccurredAt >= latestPlan.Envelope.OccurredAt)
            .Select(r => r.Event)
            .ToList();

        var nextPage = khatmaReads.Count == 0
            ? plan.StartPage
            : Math.Max(plan.StartPage, khatmaReads.Max(r => r.ToPage) + 1);

        var readToday = khatmaReads.Where(r => r.Date == date).Sum(r => r.Pages);

        return new WirdProgress(plan, nextPage, readToday, plan.DaysToFinish(nextPage));
    }

    /// <inheritdoc/>
    public async Task<SijilResult<KhatmaPlan>> PlanAsync(int pagesPerDay, int startPage = 1, CancellationToken cancellationToken = default)
    {
        if (pagesPerDay is < 1 or > Mushaf.PageCount)
            return SijilResult.Failed<KhatmaPlan>("عدد الصفحات باليوم لازم يكون بين 1 و604.");

        if (startPage is < 1 or > Mushaf.PageCount)
            return SijilResult.Failed<KhatmaPlan>("صفحة البداية لازم تكون بين 1 و604.");

        var plan = new KhatmaPlan(pagesPerDay, startPage, dateTimeProvider.Today);

        var appended = await store.AppendAsync(new KhatmaPlanned(plan.PagesPerDay, plan.StartPage, plan.StartedOn), cancellationToken);

        return appended.Map(_ => plan);
    }

    /// <inheritdoc/>
    public async Task<SijilResult<WirdProgress>> ReadUntilAsync(int toPage, CancellationToken cancellationToken = default)
    {
        var today = dateTimeProvider.Today;

        var progress = await GetProgressAsync(today, cancellationToken);
        if (progress.IsFailed)
            return progress;

        var fromPage = progress.Value.NextPage;

        if (toPage < fromPage)
            return SijilResult.Failed<WirdProgress>($"إنت أصلاً تجاوزت الصفحة {toPage}.");

        if (toPage > Mushaf.PageCount)
            return SijilResult.Failed<WirdProgress>("المصحف 604 صفحات.");

        var appended = await store.AppendAsync(new WirdRead(today, fromPage, toPage), cancellationToken);
        if (appended.IsFailed)
            return SijilResult.Failed<WirdProgress>(appended.Message);

        return await GetProgressAsync(today, cancellationToken);
    }
}
