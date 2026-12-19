using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Sijil.Commands.Models;
using Sijil.Commands.Services;
using Sijil.Core.Abstractions;
using Sijil.Core.Formatting;
using Sijil.Notes.Abstractions;
using Sijil.Prayer.Models;
using Sijil.Reports.Abstractions;
using Sijil.Sync.Abstractions;
using Sijil.Sync.Options;

namespace Sijil.Sync.Services;

/// <summary>
/// The link with Claude (Duet), through Drive only:
/// Sijil writes <c>claude/today.md</c> for Claude to read, and acts on requests Claude writes in <c>claude/inbox.md</c>.
/// </summary>
public sealed partial class ClaudeBridge(
    IReportService reports,
    INotesService notes,
    ICommandService commands,
    IDateTimeProvider dateTimeProvider,
    ISyncTarget target,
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

        md.AppendLine("---")
          .AppendLine($"لتطلب شي من سِجِل، ضيف سطر بـ {SyncPaths.ClaudeInbox} بهالشكل: `- [ ] موعد بكرا 5 مع أحمد`");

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

    private async Task<bool> ActAsync(string text, CancellationToken cancellationToken)
    {
        var parsed = commands.Preview(text);

        if (parsed is { Kind: CommandKind.Appointment or CommandKind.Task, CanExecute: true })
            return (await commands.ExecuteAsync(parsed, cancellationToken)).IsSucceeded;

        var note = await notes.CaptureAsync(text, string.Empty, [InboxTag], cancellationToken: cancellationToken);
        return note.IsSucceeded;
    }

    [GeneratedRegex(@"^(?<indent>\s*)- \[ \]\s+(?<text>.+?)\s*$")]
    private static partial Regex OpenItem();
}
