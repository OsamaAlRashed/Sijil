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
        var events = await store.ReadEventsAsync(QuranStream, cancellationToken);

        var undone = events.Select(e => e.Event).OfType<WirdMarkUndone>().Select(u => u.EventId).ToHashSet();
        var latestPlan = events.LastOrDefault(e => e.Event is KhatmaPlanned);
        var planned = latestPlan?.Event as KhatmaPlanned;
        var plan = planned is null
            ? KhatmaPlan.Default(dateTimeProvider.Today)
            : new KhatmaPlan(planned.PagesPerDay, planned.StartPage, planned.StartedOn);

        // Only marks made since the current plan started, and not taken back, count toward this khatma.
        var marks = events
            .Where(e => latestPlan is null || e.Envelope.OccurredAt >= latestPlan.Envelope.OccurredAt)
            .Where(e => !undone.Contains(e.Envelope.Id))
            .Select(e => e.Event)
            .Where(e => e is WirdRead or WirdStoppedAt)
            .ToList();

        // Each mark sets where the reader is (absolutely: a mark can move back to fix a mistake).
        // Pages read on a day are the net move over that day, never below zero.
        var nextPage = plan.StartPage;
        var startOfDay = plan.StartPage;
        WirdStoppedAt? lastStop = null;

        foreach (var mark in marks)
        {
            var (markDate, position) = mark switch
            {
                WirdRead read => (read.Date, read.ToPage + 1),
                WirdStoppedAt stop => (stop.Date, stop.ThroughPage + 1),
                _ => (DateOnly.MinValue, nextPage),
            };

            if (markDate > date)
                break;

            if (markDate < date)
                startOfDay = position;

            nextPage = position;
            lastStop = mark as WirdStoppedAt;
        }

        var readToday = Math.Max(0, nextPage - startOfDay);

        // The bookmark only matters while its page is still the one to read.
        var bookmark = lastStop is not null && lastStop.Page == nextPage ? new AyahRef(lastStop.Surah, lastStop.Ayah) : null;

        return new WirdProgress(plan, nextPage, readToday, plan.DaysToFinish(nextPage))
        {
            Bookmark = bookmark,
            ResumePage = Math.Min(nextPage, Mushaf.PageCount),
        };
    }

    /// <inheritdoc/>
    public async Task<SijilResult<WirdMark>> StopAtAsync(AyahText ayah, bool endsPage, CancellationToken cancellationToken = default)
    {
        var today = dateTimeProvider.Today;
        var progress = await GetProgressAsync(today, cancellationToken);
        if (progress.IsFailed)
            return SijilResult.Failed<WirdMark>(progress.Message);

        // Any ayah, ahead or behind: the reader decides where they are (a mark on the wrong page is fixed this way too).
        var fromPage = progress.Value.NextPage;
        var throughPage = endsPage ? ayah.Page : ayah.Page - 1;
        var stop = new WirdStoppedAt(today, ayah.Ref.Surah, ayah.Ref.Ayah, ayah.Page, fromPage, throughPage);

        var appended = await store.AppendAsync(stop, cancellationToken);
        if (appended.IsFailed)
            return SijilResult.Failed<WirdMark>(appended.Message);

        var after = await GetProgressAsync(today, cancellationToken);
        return after.Map(p => new WirdMark(p, appended.Value.Id));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Khatma>> GetKhatmasAsync(CancellationToken cancellationToken = default)
    {
        var events = await store.ReadEventsAsync(QuranStream, cancellationToken);
        var undone = events.Select(e => e.Event).OfType<WirdMarkUndone>().Select(u => u.EventId).ToHashSet();

        var khatmas = new List<Khatma>();
        Khatma? current = null;
        var position = 1;

        foreach (var recorded in events.Where(e => !undone.Contains(e.Envelope.Id)))
        {
            switch (recorded.Event)
            {
                case KhatmaPlanned plan:
                    // Starting again from page 1 (or the very first plan) opens a new khatma; another plan mid-way just continues it.
                    if (current is null || plan.StartPage == 1)
                    {
                        if (current is { StartedOn: not null })
                            khatmas.Add(current);

                        current = new Khatma(khatmas.Count + 1, plan.StartPage, null, null, plan.StartPage);
                    }

                    position = plan.StartPage;
                    break;

                case WirdRead or WirdStoppedAt:
                    var (date, next) = recorded.Event is WirdRead read ? (read.Date, read.ToPage + 1) : (((WirdStoppedAt)recorded.Event).Date, ((WirdStoppedAt)recorded.Event).ThroughPage + 1);
                    current ??= new Khatma(khatmas.Count + 1, position, null, null, position);
                    current = current with { StartedOn = current.StartedOn ?? date, ReachedPage = next };
                    position = next;

                    if (next > Mushaf.PageCount)
                    {
                        khatmas.Add(current with { FinishedOn = date });
                        current = null;
                        position = 1;
                    }

                    break;
            }
        }

        if (current is { StartedOn: not null })
            khatmas.Add(current);

        return [.. khatmas.AsEnumerable().Reverse()];
    }

    /// <inheritdoc/>
    public async Task<SijilResult<WirdProgress>> UndoAsync(Guid undoId, CancellationToken cancellationToken = default)
    {
        var appended = await store.AppendAsync(new WirdMarkUndone(undoId), cancellationToken);
        if (appended.IsFailed)
            return SijilResult.Failed<WirdProgress>(appended.Message);

        return await GetProgressAsync(dateTimeProvider.Today, cancellationToken);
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
