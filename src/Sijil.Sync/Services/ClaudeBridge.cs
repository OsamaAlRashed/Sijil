using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Sijil.Commands.Abstractions;
using Sijil.Commands.Models;
using Sijil.Commands.Services;
using Sijil.Core.Abstractions;
using Sijil.Core.Formatting;
using Sijil.Notes.Abstractions;
using Sijil.Prayer.Models;
using Sijil.Reports.Abstractions;
using Sijil.Sync.Abstractions;
using Sijil.Sync.Events;
using Sijil.Sync.Options;

namespace Sijil.Sync.Services;

/// <summary>
/// The link with Claude (Duet), through Drive only:
/// Sijil writes <c>claude/today.md</c> for Claude to read, and acts on the request files Claude creates
/// (<c>SijilRequest…</c>, anywhere in Drive). <c>claude/inbox.md</c> stays for requests typed by hand.
/// </summary>
public sealed partial class ClaudeBridge(
    IReportService reports,
    INotesService notes,
    ICommandService commands,
    IClaudeQueue queue,
    IDateTimeProvider dateTimeProvider,
    ISyncTarget target,
    IEventStore store,
    IOptionsMonitor<SyncOptions> options)
{
    public const string InboxTag = "claude";

    private const string InboxTemplate = """
        # طلبات لسِجِل

        اكتب كل طلب بسطر لحالو يبلّش بـ «- [ ]»، وسِجِل بينفّذه أول ما يتزامن وبيحط عليه [x].
        المواعيد والمهام بتنضاف مباشرة، وأي شي تاني بيروح لصندوق الملاحظات.

        أمثلة (بدون الشرطة، مشان ما تتنفّذ):
        [ ] موعد بكرا 5 مع أحمد بالمول
        [ ] مهمة اشتري خبز قبل المغرب
        [ ] ملاحظة: فكرة فيديو جديد

        """;

    /// <summary>Writes today's summary. Returns false when the user turned the summary off.</summary>
    public async Task<bool> WriteSummaryAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.CurrentValue;
        if (!settings.WriteClaudeSummary)
            return false;

        var today = dateTimeProvider.Today;
        var report = await reports.GetDayAsync(today, cancellationToken);

        var md = new StringBuilder()
            .AppendLine($"# سِجِل · {ArabicDate.Format(today, withYear: true)}")
            .AppendLine()
            .AppendLine($"_آخر تحديث: {dateTimeProvider.Now:HH:mm}_")
            .AppendLine();

        if (report.IsSucceeded && settings.SummaryIncludesPrayerAndWird)
        {
            md.AppendLine("## الصلاة");
            foreach (var p in report.Value.Prayers.Prayers)
                md.AppendLine($"- {p.Prayer.ToArabic()} {p.Adhan:HH:mm}: {(p.IsPrayed ? $"تمت {p.PrayedAt:HH:mm}" : "لسا")}");

            var wird = report.Value.Wird;
            md.AppendLine()
              .AppendLine("## الورد")
              .AppendLine($"- اليوم: {wird.PagesReadToday} من {wird.Plan.PagesPerDay} صفحات")
              .AppendLine($"- الختمة: الصفحة {wird.NextPage} من 604 ({wird.Percent}%)")
              .AppendLine();
        }

        if (report.IsSucceeded && settings.SummaryIncludesAgenda)
        {
            md.AppendLine("## المواعيد");
            if (report.Value.Appointments.Count == 0)
                md.AppendLine("- ما في مواعيد");

            foreach (var a in report.Value.Appointments)
                md.AppendLine($"- {a.Start:HH:mm}–{a.End:HH:mm} {a.Title}{(a.Place is null ? "" : $" ({a.Place})")}");

            md.AppendLine()
              .AppendLine($"## المهام: {report.Value.TasksDone} من {report.Value.TasksTotal}")
              .AppendLine();
        }

        if (settings.SummaryIncludesPinnedNotes)
        {
            var pinned = (await notes.GetAsync(cancellationToken: cancellationToken)).Where(n => n.IsPinned).ToList();
            if (pinned.Count > 0)
            {
                md.AppendLine("## ملاحظات مثبّتة");
                foreach (var n in pinned)
                    md.AppendLine($"- **{n.Title}**: {n.Body}");
                md.AppendLine();
            }
        }

        var waiting = await queue.GetPendingAsync(cancellationToken);
        if (waiting.Count > 0)
        {
            md.AppendLine("## أوامر ما فهمها سِجِل (صحّحها وابعتها)");
            foreach (var q in waiting)
            {
                if (!q.IsVoice)
                    md.AppendLine($"- `#{q.Code}` {q.Text}");
                else if (q.Text.Length > 0)
                    md.AppendLine($"- `#{q.Code}` 🎙 (أمر صوتي، هاد يلي سمعو الموبايل وممكن يكون فيه غلط بالسمع) {q.Text}");
                else
                    md.AppendLine($"- `#{q.Code}` 🎙 (أمر صوتي ما انكتب نصّو، ما في شي تصححه: اتركه لأسامة يسمعه)");
            }
            md.AppendLine()
              .AppendLine("لكل واحد: سطر بملف طلبات يبلّش بالرمز وبعدو الأمر بالشكل يلي سِجِل بيفهمو، مثلاً:")
              .AppendLine($"`#{waiting[0].Code} ذكرني بالدوا 3 مرات باليوم لمدة 10 أيام`")
              .AppendLine("الأشكال يلي بيفهمها: `موعد [يوم] [ساعة] مع [حدا] ب[مكان]`، `مهمة [شي] [قبل صلاة]`، `ذكرني ب[شي] [N مرات باليوم | الساعة 8 و 2 و 8 | كل N ساعات] [لمدة N أيام]`، `ملاحظة: [نص]`.")
              .AppendLine();
        }

        md.AppendLine("---")
          .AppendLine($"لتطلب شي من سِجِل: اعمل ملف نصي جديد على Drive اسمو يبلّش بـ `{SyncPaths.RequestFilePrefix}` (مثلاً `{SyncPaths.RequestFilePrefix} {dateTimeProvider.Now:yyyy-MM-dd HHmm}`)،")
          .AppendLine("وكل طلب بسطر لحالو، مثلاً: `موعد بكرا 5 مع أحمد` أو `مهمة اشتري خبز قبل المغرب`. سِجِل بينفّذه بأول مزامنة، ومرة وحدة بس.");

        await target.WriteTextAsync(SyncPaths.ClaudeSummary, md.ToString(), cancellationToken);

        return true;
    }

    /// <summary>
    /// Acts on each unchecked <c>- [ ] …</c> line in the inbox, then ticks it.
    /// Appointments and tasks are created directly; anything else becomes a note tagged "claude".
    /// Creates the inbox with instructions the first time, so Claude has a file to edit.
    /// </summary>
    public async Task<int> ImportInboxAsync(CancellationToken cancellationToken = default)
    {
        if (!options.CurrentValue.ImportClaudeInbox)
            return 0;

        var content = await target.ReadTextAsync(SyncPaths.ClaudeInbox, cancellationToken);
        if (content is null)
        {
            await target.WriteTextAsync(SyncPaths.ClaudeInbox, InboxTemplate, cancellationToken);
            return 0;
        }

        var imported = 0;
        var lines = content.Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            var match = OpenItem().Match(lines[i]);
            if (!match.Success)
                continue;

            var text = match.Groups["text"].Value.Trim();

            if (await ActAsync(text, cancellationToken))
            {
                lines[i] = OpenItem().Replace(lines[i], "${indent}- [x] ${text}");
                imported++;
            }
        }

        if (imported > 0)
            await target.WriteTextAsync(SyncPaths.ClaudeInbox, string.Join('\n', lines), cancellationToken);

        return imported;
    }

    /// <summary>
    /// Acts on every request file from Claude that hasn't been handled yet, one line per request.
    /// Handled files are recorded as events (Sijil can't delete Claude's files), so each runs once across all devices.
    /// </summary>
    public async Task<int> ImportRequestsAsync(CancellationToken cancellationToken = default)
    {
        if (!options.CurrentValue.ImportClaudeInbox)
            return 0;

        var files = await target.ListRequestsAsync(cancellationToken);
        if (files.Count == 0)
            return 0;

        var handled = (await store.ReadAsync<ClaudeRequestHandled>(cancellationToken: cancellationToken))
            .Select(e => e.Event.FileId)
            .ToHashSet(StringComparer.Ordinal);

        var imported = 0;

        foreach (var file in files.Where(f => !handled.Contains(f.Id)))
        {
            var items = 0;

            foreach (var request in ParseRequests(file.Content))
            {
                if (await ActAsync(request, cancellationToken))
                    items++;
            }

            await store.AppendAsync(new ClaudeRequestHandled(file.Id, file.Name, items), cancellationToken);
            imported += items;
        }

        return imported;
    }

    /// <summary>One request per line. Headings, ticked items and blank lines are skipped; bullets and numbers are stripped.</summary>
    internal static IEnumerable<string> ParseRequests(string content)
    {
        foreach (var raw in content.Replace("\r", string.Empty).Split('\n'))
        {
            var line = raw.Trim().TrimStart('\uFEFF');
            // Markdown headings ("# …", "## …") are skipped; "#3f9a2 …" answers a queued command and is kept.
            if (line.Length == 0 || DoneItem().IsMatch(line) || (line.StartsWith('#') && !QueueAnswer().IsMatch(line)))
                continue;

            var text = Bullet().Replace(line, string.Empty).Trim();
            if (text.Length > 0)
                yield return text;
        }
    }

    private async Task<bool> ActAsync(string text, CancellationToken cancellationToken)
    {
        // Claude's reading of a command Sijil queued for it: "#3f9a2 ذكرني بالدوا 3 مرات باليوم".
        if (QueueAnswer().Match(text) is { Success: true } answer)
            return (await queue.ResolveAsync(answer.Groups["code"].Value, answer.Groups["command"].Value, cancellationToken)).IsSucceeded;

        var parsed = commands.Preview(text);

        if (parsed is { Kind: CommandKind.Appointment or CommandKind.Task or CommandKind.Reminder, CanExecute: true })
            return (await commands.ExecuteAsync(parsed, cancellationToken)).IsSucceeded;

        var note = await notes.CaptureAsync(text, string.Empty, [InboxTag], cancellationToken: cancellationToken);
        return note.IsSucceeded;
    }

    [GeneratedRegex(@"^(?<indent>\s*)- \[ \]\s+(?<text>.+?)\s*$")]
    private static partial Regex OpenItem();

    [GeneratedRegex(@"^#(?<code>[0-9a-fA-F]{5})\s+(?<command>.+?)\s*$")]
    private static partial Regex QueueAnswer();

    [GeneratedRegex(@"^[-*•]\s*\[[xX]\]")]
    private static partial Regex DoneItem();

    [GeneratedRegex(@"^(?:[-*•]\s*(?:\[\s?\]\s*)?|\d+[.)]\s+)")]
    private static partial Regex Bullet();
}
