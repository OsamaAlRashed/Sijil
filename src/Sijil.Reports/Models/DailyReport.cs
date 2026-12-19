using Sijil.Agenda.Models;
using Sijil.Prayer.Models;
using Sijil.Quran.Models;

namespace Sijil.Reports.Models;

/// <summary>
/// Everything the "Today" report shows.
/// </summary>
public sealed record DailyReport(
    DateOnly Date,
    int Score,
    PrayerDayOverview Prayers,
    int PrayersOnTime,
    WirdProgress Wird,
    IReadOnlyList<Appointment> Appointments,
    int TasksDone,
    int TasksTotal,
    int NotesCaptured)
{
    public bool AllPrayed => Prayers.PrayedCount == 5;
}
