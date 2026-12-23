using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Results;
using Sijil.Notes.Abstractions;
using Sijil.Notes.Events;
using Sijil.Notes.Models;
using Sijil.Quran.Models;

namespace Sijil.Notes.Services;

/// <inheritdoc/>
public sealed class NotesService(IEventStore store, IDateTimeProvider dateTimeProvider) : INotesService
{
    private static readonly EventQuery NotesStream = EventQuery.ForStream("notes");

    /// <inheritdoc/>
    public async Task<SijilResult<Note>> CaptureAsync(
        string title,
        string body,
        IEnumerable<string>? tags = null,
        AyahRef? ayah = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
            return SijilResult.Failed<Note>("الملاحظة فاضية.");

        var now = dateTimeProvider.Now;
        var captured = new NoteCaptured(Guid.CreateVersion7(now), title.Trim(), body.Trim(), NormalizeTags(tags), ayah);

        var appended = await store.AppendAsync(captured, cancellationToken);

        return appended.Map(_ => new Note(captured.NoteId, captured.Title, captured.Body, captured.Tags, ayah, false, false, now, now));
    }

    /// <inheritdoc/>
    public Task<SijilResult<Note>> EditAsync(Guid noteId, string title, string body, IEnumerable<string> tags, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeTags(tags);
        return ChangeAsync(noteId, new NoteEdited(noteId, title.Trim(), body.Trim(), normalized),
            (n, at) => n with { Title = title.Trim(), Body = body.Trim(), Tags = normalized, UpdatedAt = at }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<SijilResult<Note>> PinAsync(Guid noteId, bool isPinned, CancellationToken cancellationToken = default)
        => ChangeAsync(noteId, new NotePinned(noteId, isPinned), (n, at) => n with { IsPinned = isPinned, UpdatedAt = at }, cancellationToken);

    /// <inheritdoc/>
    public Task<SijilResult<Note>> ArchiveAsync(Guid noteId, CancellationToken cancellationToken = default)
        => ChangeAsync(noteId, new NoteArchived(noteId), (n, at) => n with { IsArchived = true, UpdatedAt = at }, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Note>> GetAsync(string? tag = null, CancellationToken cancellationToken = default)
    {
        var normalized = tag is null ? null : NormalizeTag(tag);
        var all = await ProjectAsync(cancellationToken);

        return all.Values
            .Where(n => !n.IsArchived)
            .Where(n => normalized is null || n.Tags.Contains(normalized))
            .OrderByDescending(n => n.IsPinned)
            .ThenByDescending(n => n.UpdatedAt)
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<SijilResult<NoteImage>> AddImageAsync(Guid noteId, string contentType, string data, CancellationToken cancellationToken = default)
    {
        if (!contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            return SijilResult.Failed<NoteImage>("هاد مو صورة.");

        var bytes = new byte[data.Length];
        if (!Convert.TryFromBase64String(data, bytes, out var length) || length == 0)
            return SijilResult.Failed<NoteImage>("ما قدرت إقرا الصورة.");

        if (length > NoteImage.MaxBytes)
            return SijilResult.Failed<NoteImage>("الصورة كبيرة كتير.");

        var all = await ProjectAsync(cancellationToken);
        if (!all.TryGetValue(noteId, out var note) || note.IsArchived)
            return SijilResult.Failed<NoteImage>("الملاحظة مو موجودة.");

        var image = new NoteImage(Guid.CreateVersion7(dateTimeProvider.Now), contentType.ToLowerInvariant(), data);
        var appended = await store.AppendAsync(new NoteImageAdded(noteId, image.Id, image.ContentType, image.Data), cancellationToken);
        return appended.Map(_ => image);
    }

    /// <inheritdoc/>
    public Task<SijilResult<Note>> RemoveImageAsync(Guid noteId, Guid imageId, CancellationToken cancellationToken = default)
        => ChangeAsync(noteId, new NoteImageRemoved(noteId, imageId),
            (n, at) => n with { Images = n.Images.Where(i => i.Id != imageId).ToList(), UpdatedAt = at }, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Note>> GetArchivedAsync(CancellationToken cancellationToken = default)
        => (await ProjectAsync(cancellationToken)).Values.Where(n => n.IsArchived).OrderByDescending(n => n.UpdatedAt).ToList();

    /// <inheritdoc/>
    public async Task<SijilResult<Note>> RestoreAsync(Guid noteId, CancellationToken cancellationToken = default)
    {
        var all = await ProjectAsync(cancellationToken);
        if (!all.TryGetValue(noteId, out var note))
            return SijilResult.Failed<Note>("الملاحظة مو موجودة.");

        if (!note.IsArchived)
            return note;

        var appended = await store.AppendAsync(new NoteRestored(noteId), cancellationToken);
        return appended.Map(envelope => note with { IsArchived = false, UpdatedAt = envelope.OccurredAt });
    }

    private async Task<SijilResult<Note>> ChangeAsync<TEvent>(
        Guid noteId,
        TEvent change,
        Func<Note, DateTimeOffset, Note> apply,
        CancellationToken cancellationToken)
        where TEvent : class, ISijilEvent
    {
        var all = await ProjectAsync(cancellationToken);

        if (!all.TryGetValue(noteId, out var note) || note.IsArchived)
            return SijilResult.Failed<Note>("الملاحظة مو موجودة.");

        var appended = await store.AppendAsync(change, cancellationToken);

        return appended.Map(envelope => apply(note, envelope.OccurredAt));
    }

    private async Task<Dictionary<Guid, Note>> ProjectAsync(CancellationToken cancellationToken)
    {
        var events = await store.ReadEventsAsync(NotesStream, cancellationToken);
        var notes = new Dictionary<Guid, Note>();

        foreach (var (envelope, @event) in events)
        {
            var at = envelope.OccurredAt;

            switch (@event)
            {
                case NoteCaptured e:
                    notes[e.NoteId] = new Note(e.NoteId, e.Title, e.Body, e.Tags, e.Ayah, false, false, at, at);
                    break;

                case NoteEdited e when notes.TryGetValue(e.NoteId, out var n):
                    notes[n.Id] = n with { Title = e.Title, Body = e.Body, Tags = e.Tags, UpdatedAt = at };
                    break;

                case NotePinned e when notes.TryGetValue(e.NoteId, out var n):
                    notes[n.Id] = n with { IsPinned = e.IsPinned, UpdatedAt = at };
                    break;

                case NoteArchived e when notes.TryGetValue(e.NoteId, out var n):
                    notes[n.Id] = n with { IsArchived = true, UpdatedAt = at };
                    break;

                case NoteRestored e when notes.TryGetValue(e.NoteId, out var restored):
                    notes[restored.Id] = restored with { IsArchived = false, UpdatedAt = at };
                    break;

                case NoteImageAdded e when notes.TryGetValue(e.NoteId, out var n):
                    notes[n.Id] = n with { Images = [.. n.Images, new NoteImage(e.ImageId, e.ContentType, e.Data)], UpdatedAt = at };
                    break;

                case NoteImageRemoved e when notes.TryGetValue(e.NoteId, out var n):
                    notes[n.Id] = n with { Images = n.Images.Where(i => i.Id != e.ImageId).ToList(), UpdatedAt = at };
                    break;
            }
        }

        return notes;
    }

    /// <summary>"#Ideas", " ideas " and "IDEAS" are the same tag.</summary>
    internal static IReadOnlyList<string> NormalizeTags(IEnumerable<string>? tags)
        => (tags ?? [])
            .Select(NormalizeTag)
            .Where(t => t.Length > 0)
            .Distinct()
            .ToList();

    internal static string NormalizeTag(string tag)
        => tag.Trim().TrimStart('#').Trim().Replace(' ', '_').ToLowerInvariant();
}
