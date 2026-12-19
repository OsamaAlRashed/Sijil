using Sijil.Agenda.Events;
using Sijil.Agenda.Tasks;
using Sijil.Core.Events;
using Sijil.Notes.Events;
using Sijil.Prayer.Events;
using Sijil.Prayer.Models;
using Sijil.Quran.Events;

namespace Sijil.App.Services;

/// <summary>
/// One line of "سجل اليوم": the log itself, in words.
/// </summary>
public sealed record LogLine(DateTimeOffset At, string Text, string Tone);

/// <summary>
/// Turns events into the Arabic lines of the day's log. Tone is a CSS hint: prayer, quran, agenda, note, todo, muted.
/// </summary>
public static class EventDescriber
{
    public static LogLine? Describe(RecordedEvent<ISijilEvent> recorded)
    {
        var at = recorded.Envelope.OccurredAt;

        return recorded.Event switch
        {
            PrayerMarked e => new LogLine(at, $"صلاة {e.Prayer.ToArabic()} ✓", "prayer"),
            PrayerSnoozed e => new LogLine(at, $"{e.Prayer.ToArabic()} · تأجيل التذكير", "muted"),
            WirdRead e => new LogLine(at, e.Pages == 1 ? $"ورد · صفحة {e.FromPage}" : $"ورد · {e.Pages} صفحات ({e.FromPage}–{e.ToPage})", "quran"),
            KhatmaPlanned e => new LogLine(at, $"خطة ختمة جديدة · {e.PagesPerDay} صفحات باليوم", "quran"),
            AppointmentScheduled e => new LogLine(at, $"موعد جديد: {e.Title} · {e.Start:HH:mm}", "agenda"),
            AppointmentCompleted => new LogLine(at, "خلص موعد ✓", "agenda"),
            NoteCaptured e => new LogLine(at, $"ملاحظة: {e.Title}", "note"),
            TaskAdded e => new LogLine(at, $"مهمة: {e.Title}", "todo"),
            TaskCompleted => new LogLine(at, "خلصت مهمة ✓", "todo"),
            _ => null,
        };
    }
}
