namespace Sijil.Agenda.Reminders;

/// <summary>What the user asks for: "الدوا، 3 مرات باليوم، لمدة 10 أيام".</summary>
public sealed record ReminderRequest(string Title, IReadOnlyList<TimeOnly> Times, DateOnly Start, int? Days);

/// <summary>A repeating reminder, replayed from its events.</summary>
public sealed record RecurringReminder(
    Guid Id,
    string Title,
    IReadOnlyList<TimeOnly> Times,
    DateOnly Start,
    int? Days,
    bool IsStopped)
{
    /// <summary>The last day it fires, or null when it runs until stopped.</summary>
    public DateOnly? End => Days is { } days ? Start.AddDays(days - 1) : null;

    public bool IsActiveOn(DateOnly date) => !IsStopped && date >= Start && (End is not { } end || date <= end);

    /// <summary>Which day of the course this is (1-based): "اليوم 3 من 10".</summary>
    public int DayNumber(DateOnly date) => date.DayNumber - Start.DayNumber + 1;

    public bool IsFinished(DateOnly today) => IsStopped || (End is { } end && today > end);
}

/// <summary>One time on one day.</summary>
public sealed record ReminderOccurrence(Guid ReminderId, string Title, DateOnly Date, TimeOnly Time, DateTimeOffset At, bool IsDone)
{
    /// <summary>A stable notification id for this time on this day (range 700,000,000–799,999,999).</summary>
    public int NotificationId
        => 700_000_000 + (int)((uint)HashCode.Combine(ReminderId, Date.DayNumber, Time.Ticks) % 100_000_000);
}

/// <summary>Sensible default times when someone says "N مرات باليوم".</summary>
public static class ReminderTimes
{
    public static IReadOnlyList<TimeOnly> Spread(int timesPerDay) => timesPerDay switch
    {
        <= 1 => [new(9, 0)],
        2 => [new(9, 0), new(21, 0)],
        3 => [new(8, 0), new(14, 0), new(20, 0)],
        4 => [new(8, 0), new(12, 0), new(16, 0), new(20, 0)],
        _ => Enumerable.Range(0, Math.Min(timesPerDay, 12))
            .Select(i => new TimeOnly(8, 0).AddMinutes(i * (14 * 60 / (Math.Min(timesPerDay, 12) - 1))))
            .ToList(),
    };

    /// <summary>Every <paramref name="hours"/> hours from 8 in the morning to 10 at night: "كل 4 ساعات".</summary>
    public static IReadOnlyList<TimeOnly> Every(int hours)
    {
        hours = Math.Clamp(hours, 1, 12);
        var times = new List<TimeOnly>();
        for (var h = 8; h <= 22; h += hours)
            times.Add(new TimeOnly(h, 0));
        return times;
    }
}
