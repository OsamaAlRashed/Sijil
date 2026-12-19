using Microsoft.Extensions.Options;
using Sijil.Agenda.Abstractions;
using Sijil.Agenda.Tasks;
using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;
using Sijil.Notes.Events;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Options;
using Sijil.Quran.Abstractions;
using Sijil.Reports.Abstractions;
using Sijil.Reports.Models;

namespace Sijil.Reports.Services;

/// <inheritdoc/>
public sealed class ReportService(
    IPrayerService prayers,
    IWirdService wird,
    IAgendaService agenda,
    ITaskService tasks,
    IEventStore store,
    IDateTimeProvider dateTimeProvider,
    IOptionsMonitor<PrayerOptions> prayerOptions) : IReportService
{
    /// <inheritdoc/>
    public async Task<SijilResult<DailyReport>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var prayerDay = await prayers.GetDayAsync(date, cancellationToken);
        if (prayerDay.IsFailed)
            return SijilResult.Failed<DailyReport>(prayerDay.Message);

        var progress = await wird.GetProgressAsync(date, cancellationToken);
        if (progress.IsFailed)
            return SijilResult.Failed<DailyReport>(progress.Message);

        var appointments = await agenda.GetDayAsync(date, cancellationToken);
        var todos = await tasks.GetDayAsync(date, cancellationToken);

        var offset = dateTimeProvider.TimeZone.GetUtcOffset(date.ToDateTime(TimeOnly.MinValue));
        var notes = await store.ReadAsync<NoteCaptured>(EventQuery.ForDay(date, offset), cancellationToken);

        var lateAfter = prayerOptions.CurrentValue.LateAfter;
        var onTime = prayerDay.Value.Prayers.Count(p => p.IsPrayed && !p.IsLate(lateAfter));

        return new DailyReport(
            date,
            DailyScore.Compute(prayerDay.Value, lateAfter, progress.Value),
            prayerDay.Value,
            onTime,
            progress.Value,
            appointments,
            todos.Count(t => t.IsDone),
            todos.Count,
            notes.Count);
    }

    /// <inheritdoc/>
    public async Task<SijilResult<IReadOnlyList<DailyReport>>> GetRangeAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        if (to < from)
            return SijilResult.Failed<IReadOnlyList<DailyReport>>("الفترة بتخلص قبل ما تبلّش.");

        var reports = new List<DailyReport>(to.DayNumber - from.DayNumber + 1);

        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var report = await GetDayAsync(day, cancellationToken);
            if (report.IsFailed)
                return SijilResult.Failed<IReadOnlyList<DailyReport>>(report.Message);

            reports.Add(report.Value);
        }

        return reports;
    }

    /// <inheritdoc/>
    public async Task<int> GetPrayerStreakAsync(DateOnly lastDay, CancellationToken cancellationToken = default)
    {
        const int maxDays = 366;
        var streak = 0;

        for (var day = lastDay; streak < maxDays; day = day.AddDays(-1))
        {
            var prayerDay = await prayers.GetDayAsync(day, cancellationToken);
            if (prayerDay.IsFailed || prayerDay.Value.PrayedCount < 5)
                break;

            streak++;
        }

        return streak;
    }
}
