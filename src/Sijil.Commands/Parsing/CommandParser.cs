using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sijil.Agenda.Services;
using Sijil.Commands.Models;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;

namespace Sijil.Commands.Parsing;

/// <summary>
/// Understands short commands written the way people talk (Levantine and Gulf Arabic, or fusha):
/// <list type="bullet">
/// <item><c>موعد بكرا 5 مع أحمد بالمول</c></item>
/// <item><c>اجتماع الخميس الجاي الساعة 10 ونص</c></item>
/// <item><c>مهمة اشتري خبز قبل المغرب</c></item>
/// <item><c>ملاحظة: فكرة فيديو #لعبة_لاب</c></item>
/// <item><c>ورد لصفحة 52</c></item>
/// </list>
/// Pure: the caller supplies "now" and the day's prayer times, so it's fully testable.
/// </summary>
public static partial class CommandParser
{
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(1);

    private static readonly Dictionary<string, CommandKind> KindWords = new()
    {
        ["موعد"] = CommandKind.Appointment,
        ["اجتماع"] = CommandKind.Appointment,
        ["لقاء"] = CommandKind.Appointment,
        ["زيارة"] = CommandKind.Appointment,
        ["مهمة"] = CommandKind.Task,
        ["مهمه"] = CommandKind.Task,
        ["لازم"] = CommandKind.Task,
        ["ملاحظة"] = CommandKind.Note,
        ["ملاحظه"] = CommandKind.Note,
        ["فكرة"] = CommandKind.Note,
        ["فكره"] = CommandKind.Note,
        ["ورد"] = CommandKind.Wird,
        ["قرأت"] = CommandKind.Wird,
        ["قريت"] = CommandKind.Wird,
        ["ذكرني"] = CommandKind.Reminder,
        ["ذكّرني"] = CommandKind.Reminder,
        ["تذكير"] = CommandKind.Reminder,
        ["نبهني"] = CommandKind.Reminder,
        ["نبّهني"] = CommandKind.Reminder,
    };

    /// <summary>Words kept in the title because they say what the appointment is.</summary>
    private static readonly HashSet<string> MeaningfulKindWords = ["اجتماع", "لقاء", "زيارة", "فكرة", "فكره"];

    private static readonly Dictionary<string, DayOfWeek> Weekdays = new()
    {
        ["سبت"] = DayOfWeek.Saturday,
        ["احد"] = DayOfWeek.Sunday,
        ["أحد"] = DayOfWeek.Sunday,
        ["اثنين"] = DayOfWeek.Monday,
        ["إثنين"] = DayOfWeek.Monday,
        ["الاثنين"] = DayOfWeek.Monday,
        ["تنين"] = DayOfWeek.Monday,
        ["اتنين"] = DayOfWeek.Monday,
        ["ثلاثاء"] = DayOfWeek.Tuesday,
        ["ثلاثا"] = DayOfWeek.Tuesday,
        ["تلاتا"] = DayOfWeek.Tuesday,
        ["تلات"] = DayOfWeek.Tuesday,
        ["اربعاء"] = DayOfWeek.Wednesday,
        ["أربعاء"] = DayOfWeek.Wednesday,
        ["اربعا"] = DayOfWeek.Wednesday,
        ["أربعا"] = DayOfWeek.Wednesday,
        ["خميس"] = DayOfWeek.Thursday,
        ["جمعة"] = DayOfWeek.Friday,
        ["جمعه"] = DayOfWeek.Friday,
    };

    private static readonly Dictionary<string, PrayerName> PrayerWords = new()
    {
        ["الفجر"] = PrayerName.Fajr,
        ["الظهر"] = PrayerName.Dhuhr,
        ["الضهر"] = PrayerName.Dhuhr,
        ["العصر"] = PrayerName.Asr,
        ["المغرب"] = PrayerName.Maghrib,
        ["العشاء"] = PrayerName.Isha,
        ["العشا"] = PrayerName.Isha,
    };

    private static readonly HashSet<string> Tomorrow = ["بكرا", "بكرة", "بكره", "بكرى", "غدا", "غداً", "غدًا", "باكر"];
    private static readonly HashSet<string> Today = ["اليوم", "هلأ", "هلق", "الحين"];
    private static readonly HashSet<string> NextWeek = ["الجاي", "الجاية", "الجاييه", "القادم", "القادمة", "الياي"];
    private static readonly HashSet<string> TimePrefixes = ["الساعة", "الساعه", "ساعة", "ساعه", "ع", "على", "عالساعة", "عالساعه"];
    private static readonly HashSet<string> Morning = ["الصبح", "صباحا", "صباحاً", "الصباح", "صبحا"];
    private static readonly HashSet<string> Evening = ["المسا", "مساء", "مساءً", "مساءا", "بالليل", "الليل", "ليلا", "ليلاً", "العصر", "عصرا", "عصراً", "المغرب"];
    private static readonly HashSet<string> Noon = ["الظهر", "الضهر", "ظهرا", "ظهراً"];

    public static ParsedCommand Parse(string input, DateTimeOffset now, Func<DateOnly, PrayerDay?> prayerTimes)
    {
        var text = Normalize(input);
        var tokens = Tokenize(text);

        if (tokens.Count == 0)
            return new ParsedCommand { Kind = CommandKind.Note, Title = string.Empty, Problem = "اكتب شي." };

        var kind = KindWords.TryGetValue(tokens[0], out var k) ? k : (CommandKind?)null;
        var kindWord = kind is null ? null : tokens[0];
        var rest = kind is null ? tokens : tokens.Skip(1).ToList();

        return (kind ?? CommandKind.Note) switch
        {
            CommandKind.Appointment => ParseTimed(CommandKind.Appointment, kindWord, rest, now, prayerTimes),
            CommandKind.Task => ParseTimed(CommandKind.Task, kindWord, rest, now, prayerTimes),
            CommandKind.Wird => ParseWird(rest),
            CommandKind.Reminder => ParseReminder(rest, now),
            _ => ParseNote(kindWord, rest),
        };
    }

    #region Kinds

    private static ParsedCommand ParseTimed(
        CommandKind kind,
        string? kindWord,
        List<string> tokens,
        DateTimeOffset now,
        Func<DateOnly, PrayerDay?> prayerTimes)
    {
        var today = DateOnly.FromDateTime(now.DateTime);
        var used = new bool[tokens.Count];
        DateOnly? date = null;
        TimeOnly? time = null;
        (PrayerName Prayer, bool After)? anchor = null;
        TimeSpan? duration = null;
        string? with = null, place = null;
        var tags = new List<string>();

        for (var i = 0; i < tokens.Count; i++)
        {
            if (used[i])
                continue;

            var token = tokens[i];
            var next = i + 1 < tokens.Count ? tokens[i + 1] : null;

            // Dates
            if (Today.Contains(token))
            {
                date = today;
                used[i] = true;
            }
            else if (Tomorrow.Contains(token))
            {
                date = today.AddDays(1);
                used[i] = true;
            }
            else if (token == "بعد" && next is not null && (Tomorrow.Contains(next) || next is "غد" or "الغد"))
            {
                date = today.AddDays(2);
                used[i] = used[i + 1] = true;
            }
            else if (TryWeekday(token, out var weekday))
            {
                var ahead = ((int)weekday - (int)today.DayOfWeek + 7) % 7;
                if (next is not null && NextWeek.Contains(next))
                {
                    ahead = ahead == 0 ? 7 : ahead;
                    used[i + 1] = true;
                }

                date = today.AddDays(ahead);
                used[i] = true;

                if (i > 0 && tokens[i - 1] is "يوم" && !used[i - 1])
                    used[i - 1] = true;
            }
            // Relative to a prayer: "بعد العصر", "قبل المغرب"
            else if (token is "بعد" or "قبل" && next is not null && PrayerWords.TryGetValue(next, out var prayer))
            {
                anchor = (prayer, token == "بعد");
                used[i] = used[i + 1] = true;
            }
            // Duration: "لمدة ساعتين", "لمدة 30 دقيقة"
            else if (token is "لمدة" or "مدة" or "مدته" && next is not null && TryDuration(tokens, i + 1, used, out var d))
            {
                duration = d;
                used[i] = true;
            }
            // Time: "5", "5:30", "الساعة 5 ونص", "10 الصبح"
            else if (TryHour(token, out var hour, out var minute))
            {
                used[i] = true;
                if (i > 0 && TimePrefixes.Contains(tokens[i - 1]) && !used[i - 1])
                    used[i - 1] = true;

                var j = i + 1;
                if (j < tokens.Count && tokens[j] is "ونص" or "ونصف")
                {
                    minute = 30;
                    used[j++] = true;
                }
                else if (j < tokens.Count && tokens[j] is "وربع")
                {
                    minute = 15;
                    used[j++] = true;
                }
                else if (j + 1 < tokens.Count && tokens[j] is "الا" or "إلا" && tokens[j + 1] is "ربع")
                {
                    hour = (hour + 11) % 12 == 0 ? 12 : (hour + 11) % 12;
                    minute = 45;
                    used[j] = used[j + 1] = true;
                    j += 2;
                }

                string? period = null;
                if (j < tokens.Count && (Morning.Contains(tokens[j]) || Evening.Contains(tokens[j]) || Noon.Contains(tokens[j])))
                {
                    period = tokens[j];
                    used[j] = true;
                }

                time = ResolveHour(hour, minute, period);
            }
            // Who and where only make sense for appointments; in a task they're part of the title.
            else if (kind == CommandKind.Appointment && token == "مع" && next is not null)
            {
                used[i] = true;
                with = TakePhrase(tokens, i + 1, used);
            }
            else if (kind == CommandKind.Appointment && token.StartsWith("بال", StringComparison.Ordinal) && token.Length > 3)
            {
                used[i] = true;
                var restOfPlace = TakePhrase(tokens, i + 1, used);
                place = "ال" + token[3..] + (restOfPlace is null ? "" : " " + restOfPlace);
            }
            else if (kind == CommandKind.Appointment && token is "في" or "فى" or "عند" && next is not null && !PrayerWords.ContainsKey(next))
            {
                used[i] = true;
                var phrase = TakePhrase(tokens, i + 1, used);
                place = token == "عند" ? $"عند {phrase}" : phrase;
            }
            else if (token.StartsWith('#') && token.Length > 1)
            {
                tags.Add(token[1..]);
                used[i] = true;
            }
        }

        var remaining = string.Join(' ', tokens.Where((_, index) => !used[index]));
        var title = BuildTitle(kind, kindWord, remaining, with);

        var resolvedDate = date;
        DateTimeOffset? at = null;

        if (anchor is { } a)
        {
            var day = resolvedDate ?? today;
            var times = prayerTimes(day);

            if (times is not null)
            {
                var adhan = times.StartOf(a.Prayer);
                at = a.After
                    ? PrayerConflictDetector.RoundUp(adhan + PrayerConflictDetector.TimeToPray, PrayerConflictDetector.RoundingStep)
                    : kind == CommandKind.Task ? adhan : adhan - DefaultDuration;
                resolvedDate = day;
            }
        }
        else if (time is { } t)
        {
            var day = resolvedDate ?? today;
            var candidate = At(day, t, now.Offset);

            // "5" with no day means the next 5 o'clock.
            if (resolvedDate is null && candidate <= now)
                candidate = candidate.AddDays(1);

            at = candidate;
            resolvedDate = DateOnly.FromDateTime(candidate.DateTime);
        }

        if (kind == CommandKind.Task)
        {
            return new ParsedCommand
            {
                Kind = kind,
                Title = title,
                Tags = tags,
                Date = resolvedDate ?? today,
                Due = at,
                Problem = string.IsNullOrWhiteSpace(title) ? "شو المهمة؟" : null,
            };
        }

        string? problem = at is null ? "ما فهمت الوقت. جرّب: موعد بكرا 5" : null;

        return new ParsedCommand
        {
            Kind = kind,
            Title = title,
            Tags = tags,
            Date = resolvedDate,
            Start = at,
            End = at + (duration ?? DefaultDuration),
            Place = place,
            With = with,
            Problem = problem,
        };
    }

    private static ParsedCommand ParseNote(string? kindWord, List<string> tokens)
    {
        var tags = tokens.Where(t => t.StartsWith('#') && t.Length > 1).Select(t => t[1..]).ToList();
        var words = tokens.Where(t => !(t.StartsWith('#') && t.Length > 1)).ToList();

        if (kindWord is not null && MeaningfulKindWords.Contains(kindWord))
            words.Insert(0, kindWord);

        var text = string.Join(' ', words).Trim();

        // A long note gets a short title; the full text goes to the body.
        var title = text.Length <= 60 ? text : text[..60].TrimEnd() + "…";
        var body = text.Length <= 60 ? null : text;

        return new ParsedCommand
        {
            Kind = CommandKind.Note,
            Title = title,
            Body = body,
            Tags = tags,
            Problem = text.Length == 0 ? "شو بدك تكتب؟" : null,
        };
    }

    private static ParsedCommand ParseWird(List<string> tokens)
    {
        int? page = null;

        foreach (var token in tokens)
        {
            var digits = token.TrimStart('ل').TrimStart('ص');
            if (int.TryParse(digits, out var p) && p is >= 1 and <= 604)
                page = p;
        }

        return new ParsedCommand
        {
            Kind = CommandKind.Wird,
            Title = page is null ? "ورد اليوم" : $"الورد لحد صفحة {page}",
            ToPage = page,
        };
    }

    /// <summary>
    /// "ذكرني بالدوا 3 مرات باليوم لمدة 10 أيام", "تذكير فيتامين الساعة 9 الصبح", "ذكرني اشرب مي كل ساعتين",
    /// "ذكرني بالدوا الساعة 8 و 2 و 8 لمدة أسبوع". No duration means it runs until stopped.
    /// </summary>
    private static ParsedCommand ParseReminder(List<string> tokens, DateTimeOffset now)
    {
        tokens = ExpandReminderTokens(tokens);
        var used = new bool[tokens.Count];
        var periods = new List<TimeOnly>();
        int? timesPerDay = null, everyHours = null, days = null;
        var explicitTimes = new List<TimeOnly>();
        var start = DateOnly.FromDateTime(now.DateTime);

        for (var i = 0; i < tokens.Count; i++)
        {
            if (used[i])
                continue;

            var t = tokens[i];
            var next = i + 1 < tokens.Count ? tokens[i + 1] : null;

            // "3 مرات" / "مرتين" / "مرة" (+ "باليوم")
            if (int.TryParse(t, out var n) && next is not null && IsTimesWord(next))
            {
                timesPerDay = n;
                used[i] = used[i + 1] = true;
                MarkPerDay(tokens, i + 2, used);
            }
            else if (t is "مرتين")
            {
                timesPerDay = 2;
                used[i] = true;
                MarkPerDay(tokens, i + 1, used);
            }
            else if (t is "مرة" or "مره" && (next is null || PerDay.Contains(next) || next is "في" or "كل"))
            {
                timesPerDay = 1;
                used[i] = true;
                MarkPerDay(tokens, i + 1, used);
            }
            // "كل 4 ساعات" / "كل ساعتين" / "كل ساعة" / "كل يوم"
            else if (t is "كل" && next is not null)
            {
                if (next is "ساعة" or "ساعه") { everyHours = 1; used[i] = used[i + 1] = true; }
                else if (next is "ساعتين") { everyHours = 2; used[i] = used[i + 1] = true; }
                else if (int.TryParse(next, out var h) && i + 2 < tokens.Count && tokens[i + 2].StartsWith("ساع", StringComparison.Ordinal))
                {
                    everyHours = h;
                    used[i] = used[i + 1] = used[i + 2] = true;
                }
                else if (next is "يوم") { used[i] = used[i + 1] = true; }
            }
            else if (PerDay.Contains(t))
            {
                used[i] = true;
            }
            // "الساعة 8 و 2 و 8" / "ع 9 الصبح"
            else if (TimePrefixes.Contains(t) && next is not null && TryHour(next, out _, out _))
            {
                used[i] = true;
                ReadTimes(tokens, i + 1, used, explicitTimes);
            }
            else if (TryHour(t, out _, out _) && next is not null && (Morning.Contains(next) || Evening.Contains(next) || Noon.Contains(next)))
            {
                ReadTimes(tokens, i, used, explicitTimes);
            }
            // "الصبح والمسا" / "قبل النوم": times of day without a clock time
            else if (ReminderPeriod(t) is { } periodTime)
            {
                periods.Add(periodTime);
                used[i] = true;
                if (i > 0 && tokens[i - 1] is "قبل" or "بعد" or "عند" or "مع") used[i - 1] = true;
            }
            // "لمدة 10 أيام" / "10 أيام" / "لمدة أسبوع" / "شهر"
            else if (t is "لمدة" or "لمده" && next is not null && TryDays(tokens, i + 1, used, out var d1))
            {
                used[i] = true;
                days = d1;
            }
            else if (TryDays(tokens, i, used, out var d2))
            {
                days = d2;
            }
            else if (Tomorrow.Contains(t) || (t is "من" && next is not null && Tomorrow.Contains(next)))
            {
                start = start.AddDays(1);
                used[i] = true;
                if (t is "من") used[i + 1] = true;
            }
            else if (Today.Contains(t) || (t is "من" && next is not null && Today.Contains(next)))
            {
                used[i] = true;
                if (t is "من") used[i + 1] = true;
            }
        }

        var words = tokens.Where((_, i) => !used[i]).ToList();
        if (words.Count > 0 && words[0] is "اني" or "إني" or "انو" or "إنو" or "انه" or "بأني" or "باني")
            words.RemoveAt(0);
        if (words.Count > 0 && words[0].StartsWith("بال", StringComparison.Ordinal) && words[0].Length > 4)
            words[0] = words[0][1..];

        var title = string.Join(' ', words).Trim();
        var unclear = words.Any(LooksLikeSchedule);

        IReadOnlyList<TimeOnly> times = explicitTimes.Count > 0 ? explicitTimes.Distinct().Order().ToList()
            : periods.Count > 0 && (timesPerDay is null || timesPerDay == periods.Count) ? periods.Distinct().Order().ToList()
            : everyHours is { } every ? Agenda.Reminders.ReminderTimes.Every(every)
            : Agenda.Reminders.ReminderTimes.Spread(timesPerDay ?? 1);

        return new ParsedCommand
        {
            Kind = CommandKind.Reminder,
            Title = title,
            Date = start,
            Times = times,
            Days = days,
            Problem = title.Length == 0 ? "شو بدك ذكّرك فيه؟"
                : days is > Agenda.Reminders.ReminderService.MaxDays ? "المدة طويلة كتير." : null,
            IsUnclear = unclear,
        };
    }

    private static readonly Dictionary<string, int> NumberWords = new()
    {
        ["واحد"] = 1, ["وحدة"] = 1, ["وحده"] = 1,
        ["اتنين"] = 2, ["تنين"] = 2, ["اثنين"] = 2, ["إثنين"] = 2,
        ["تلات"] = 3, ["تلت"] = 3, ["تلتة"] = 3, ["تلته"] = 3, ["تلاتة"] = 3, ["تلاته"] = 3, ["ثلاث"] = 3, ["ثلاثة"] = 3, ["ثلاثه"] = 3,
        ["اربع"] = 4, ["أربع"] = 4, ["اربعة"] = 4, ["أربعة"] = 4, ["اربعه"] = 4,
        ["خمس"] = 5, ["خمسة"] = 5, ["خمسه"] = 5,
        ["ست"] = 6, ["ستة"] = 6, ["سته"] = 6,
        ["سبع"] = 7, ["سبعة"] = 7, ["سبعه"] = 7,
        ["تمان"] = 8, ["تمن"] = 8, ["ثمان"] = 8, ["تمانية"] = 8, ["ثمانية"] = 8,
        ["تسع"] = 9, ["تسعة"] = 9, ["تسعه"] = 9,
        ["عشر"] = 10, ["عشرة"] = 10, ["عشره"] = 10,
        ["حدعش"] = 11, ["تنعش"] = 12, ["اربعتعش"] = 14, ["خمستعش"] = 15,
        ["عشرين"] = 20, ["تلاتين"] = 30, ["ثلاثين"] = 30,
    };

    /// <summary>
    /// Number words to digits, a "ل" stuck to a number or a length ("لعشر" → "لمدة 10", "لأسبوع" → "لمدة أسبوع"),
    /// and "و" stuck to a time of day ("والمسا" → "المسا").
    /// </summary>
    private static List<string> ExpandReminderTokens(List<string> tokens)
    {
        var expanded = new List<string>(tokens.Count + 2);

        foreach (var token in tokens)
        {
            var t = token;

            if (t.Length > 2 && t[0] == 'ل' && t is not "لمدة" and not "لمده"
                && (NumberWords.ContainsKey(t[1..]) || int.TryParse(t[1..], out _) || IsLengthWord(t[1..]) || IsLengthWord("ا" + t[2..])))
            {
                expanded.Add("لمدة");
                t = IsLengthWord("ا" + t[2..]) && t[1] == 'أ' ? "ا" + t[2..] : t[1..];
            }
            else if (t.Length > 2 && t[0] == 'و' && ReminderPeriod(t[1..]) is not null)
            {
                t = t[1..];
            }

            expanded.Add(NumberWords.TryGetValue(t, out var n) ? n.ToString(CultureInfo.InvariantCulture) : t);
        }

        return expanded;
    }

    private static bool IsLengthWord(string token)
        => token is "يوم" or "يومين" or "ايام" or "أيام" or "اسبوع" or "أسبوع" or "اسبوعين" or "أسبوعين" or "شهر" or "شهرين";

    /// <summary>A time of day said in words: the morning dose at 9, the night one at 9 in the evening.</summary>
    private static TimeOnly? ReminderPeriod(string token) => token switch
    {
        _ when Morning.Contains(token) || token is "الفطور" or "عالفطور" => new TimeOnly(9, 0),
        _ when Noon.Contains(token) || token is "الغدا" or "عالغدا" => new TimeOnly(14, 0),
        "العصر" => new TimeOnly(17, 0),
        "المسا" or "مساء" or "مساءً" or "مساءا" or "العشا" or "عالعشا" => new TimeOnly(21, 0),
        "بالليل" or "الليل" or "ليلا" or "ليلاً" or "النوم" => new TimeOnly(22, 0),
        _ => null,
    };

    /// <summary>A leftover word that should have been part of the schedule: a number or a time-of-day word.</summary>
    private static bool LooksLikeSchedule(string word)
        => word.Any(char.IsDigit) || NumberWords.ContainsKey(word) || ReminderPeriod(word) is not null || IsLengthWord(word)
           || word is "مرات" or "مرة" or "مره" or "ساعات" or "ساعة" or "دقيقة" or "دقايق" or "كل";

    private static readonly HashSet<string> PerDay = ["باليوم", "يوميا", "يومياً", "يوميًا", "بالنهار", "اليوم"];

    private static bool IsTimesWord(string token) => token is "مرات" or "مرّات" or "مره" or "مرة" or "مرا";

    private static void MarkPerDay(List<string> tokens, int index, bool[] used)
    {
        if (index < tokens.Count && PerDay.Contains(tokens[index]))
            used[index] = true;
        else if (index + 1 < tokens.Count && tokens[index] is "في" or "كل" && tokens[index + 1] is "اليوم" or "يوم")
            used[index] = used[index + 1] = true;
    }

    /// <summary>Reads "8 و 2 و 8" (with optional period words), keeping the times in order through the day.</summary>
    private static void ReadTimes(List<string> tokens, int index, bool[] used, List<TimeOnly> times)
    {
        for (var i = index; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token is "و" && i + 1 < tokens.Count && TryHour(tokens[i + 1], out _, out _))
            {
                used[i] = true;
                continue;
            }

            var bare = token.StartsWith('و') && token.Length > 1 && char.IsDigit(token[1]) ? token[1..] : token;
            if (!TryHour(bare, out var hour, out var minute))
                break;

            used[i] = true;
            string? period = null;
            if (i + 1 < tokens.Count && (Morning.Contains(tokens[i + 1]) || Evening.Contains(tokens[i + 1]) || Noon.Contains(tokens[i + 1])))
            {
                period = tokens[i + 1];
                used[++i] = true;
            }

            var time = period is null && hour is >= 7 and <= 12 && times.Count == 0
                ? new TimeOnly(hour % 24, minute)
                : ResolveHour(hour, minute, period);

            // "8 و 2 و 8": the second 8 is the evening one.
            if (period is null && times.Count > 0 && time <= times[^1] && time.Hour < 12)
                time = time.AddHours(12);

            times.Add(time);
        }
    }

    private static bool TryDays(List<string> tokens, int index, bool[] used, out int days)
    {
        days = 0;
        var t = tokens[index];
        var next = index + 1 < tokens.Count ? tokens[index + 1] : null;

        int? single = t switch
        {
            "يوم" or "يوما" => 1,
            "يومين" => 2,
            "اسبوع" or "أسبوع" or "جمعة" => 7,
            "اسبوعين" or "أسبوعين" => 14,
            "شهر" => 30,
            "شهرين" => 60,
            _ => null,
        };

        if (single is { } s)
        {
            days = s;
            used[index] = true;
            return true;
        }

        if (!int.TryParse(t, out var n) || next is null)
            return false;

        var unit = next switch
        {
            _ when next.StartsWith("يوم", StringComparison.Ordinal) || next.StartsWith("ايام", StringComparison.Ordinal) || next.StartsWith("أيام", StringComparison.Ordinal) => 1,
            _ when next.StartsWith("اسبوع", StringComparison.Ordinal) || next.StartsWith("أسبوع", StringComparison.Ordinal) || next.StartsWith("اسابيع", StringComparison.Ordinal) || next.StartsWith("أسابيع", StringComparison.Ordinal) => 7,
            _ when next.StartsWith("شهر", StringComparison.Ordinal) || next.StartsWith("اشهر", StringComparison.Ordinal) || next.StartsWith("أشهر", StringComparison.Ordinal) => 30,
            _ => 0,
        };

        if (unit == 0 || n < 1)
            return false;

        days = n * unit;
        used[index] = used[index + 1] = true;
        return true;
    }

    #endregion

    #region Helpers

    /// <summary>Arabic-Indic digits to ASCII, no tatweel, single spaces, and a separated "ملاحظة:".</summary>
    internal static string Normalize(string input)
    {
        var builder = new StringBuilder(input.Length);

        foreach (var c in input.Trim().TrimStart('/'))
        {
            builder.Append(c switch
            {
                >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
                >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
                'ـ' => '\0',
                '،' or ':' when builder.Length > 0 && char.IsLetter(builder[^1]) => ' ',
                _ => c,
            });
        }

        return Whitespace().Replace(builder.ToString().Replace("\0", ""), " ").Trim();
    }

    private static List<string> Tokenize(string text)
        => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

    private static bool TryWeekday(string token, out DayOfWeek day)
    {
        var bare = token.StartsWith("ال", StringComparison.Ordinal) && token.Length > 3 ? token[2..] : token;
        return Weekdays.TryGetValue(bare, out day) || Weekdays.TryGetValue(token, out day);
    }

    private static bool TryHour(string token, out int hour, out int minute)
    {
        hour = minute = 0;
        var match = HourPattern().Match(token);

        if (!match.Success)
            return false;

        hour = int.Parse(match.Groups["h"].Value);
        minute = match.Groups["m"].Success ? int.Parse(match.Groups["m"].Value) : 0;

        return hour is >= 0 and <= 23 && minute is >= 0 and <= 59;
    }

    /// <summary>
    /// "5" alone means 5 in the afternoon (people rarely book at 5 am); 7–11 mean the morning.
    /// A period word ("الصبح", "المسا", "الظهر") always wins.
    /// </summary>
    internal static TimeOnly ResolveHour(int hour, int minute, string? period)
    {
        if (hour >= 13)
            return new TimeOnly(hour, minute);

        if (period is not null && Morning.Contains(period))
            return new TimeOnly(hour == 12 ? 0 : hour, minute);

        if (period is not null && Noon.Contains(period))
            return new TimeOnly(hour <= 5 ? hour + 12 : hour, minute);

        if (period is not null && Evening.Contains(period))
            return new TimeOnly(hour == 12 ? 0 : hour + 12, minute);

        return hour switch
        {
            >= 1 and <= 6 => new TimeOnly(hour + 12, minute),
            _ => new TimeOnly(hour, minute),
        };
    }

    private static bool TryDuration(List<string> tokens, int start, bool[] used, out TimeSpan duration)
    {
        duration = default;
        var first = tokens[start];

        if (first is "ساعة" or "ساعه")
        {
            duration = TimeSpan.FromHours(1);
            used[start] = true;
        }
        else if (first is "ساعتين")
        {
            duration = TimeSpan.FromHours(2);
            used[start] = true;
        }
        else if (first is "نص" && start + 1 < tokens.Count && tokens[start + 1] is "ساعة" or "ساعه")
        {
            duration = TimeSpan.FromMinutes(30);
            used[start] = used[start + 1] = true;
        }
        else if (int.TryParse(first, out var n) && start + 1 < tokens.Count)
        {
            var unit = tokens[start + 1];
            if (unit.StartsWith("ساع", StringComparison.Ordinal))
                duration = TimeSpan.FromHours(n);
            else if (unit.StartsWith("دق", StringComparison.Ordinal))
                duration = TimeSpan.FromMinutes(n);
            else
                return false;

            used[start] = used[start + 1] = true;
        }
        else
        {
            return false;
        }

        return duration > TimeSpan.Zero;
    }

    /// <summary>Takes words until one that starts another part of the command.</summary>
    private static string? TakePhrase(List<string> tokens, int start, bool[] used)
    {
        var words = new List<string>();

        for (var i = start; i < tokens.Count; i++)
        {
            var t = tokens[i];
            var isBoundary = Today.Contains(t) || Tomorrow.Contains(t) || TryWeekday(t, out _) || TryHour(t, out _, out _)
                || TimePrefixes.Contains(t) || t is "مع" or "في" or "فى" or "عند" or "بعد" or "قبل" or "لمدة" or "يوم"
                || t.StartsWith('#') || (t.StartsWith("بال", StringComparison.Ordinal) && t.Length > 3);

            if (isBoundary || used[i])
                break;

            words.Add(t);
            used[i] = true;
        }

        return words.Count == 0 ? null : string.Join(' ', words);
    }

    private static string BuildTitle(CommandKind kind, string? kindWord, string remaining, string? with)
    {
        var lead = kindWord is not null && MeaningfulKindWords.Contains(kindWord) ? kindWord : null;
        var core = string.Join(' ', new[] { lead, remaining }.Where(s => !string.IsNullOrWhiteSpace(s)));

        if (kind == CommandKind.Appointment)
        {
            if (core.Length == 0)
                core = "موعد";

            return with is null ? core : $"{core} مع {with}";
        }

        return with is null ? core : $"{core} مع {with}".Trim();
    }

    private static DateTimeOffset At(DateOnly day, TimeOnly time, TimeSpan offset)
        => new(day.ToDateTime(time), offset);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?$")]
    private static partial Regex HourPattern();

    #endregion
}
