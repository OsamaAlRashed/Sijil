using Sijil.Core.Results;
using Sijil.Notes.Models;
using Sijil.Quran.Models;

namespace Sijil.Notes.Abstractions;

/// <summary>
/// Capturing, editing, tagging and finding notes.
/// </summary>
public interface INotesService
{
    Task<SijilResult<Note>> CaptureAsync(string title, string body, IEnumerable<string>? tags = null, AyahRef? ayah = null, CancellationToken cancellationToken = default);

    Task<SijilResult<Note>> EditAsync(Guid noteId, string title, string body, IEnumerable<string> tags, CancellationToken cancellationToken = default);

    Task<SijilResult<Note>> PinAsync(Guid noteId, bool isPinned, CancellationToken cancellationToken = default);

    Task<SijilResult<Note>> ArchiveAsync(Guid noteId, CancellationToken cancellationToken = default);

    /// <summary>Active notes, newest first, optionally with one tag.</summary>
    Task<IReadOnlyList<Note>> GetAsync(string? tag = null, CancellationToken cancellationToken = default);

    /// <summary>The archived notes, newest first.</summary>
    /// <summary>Adds a picture (base64 <paramref name="data"/>) to a note.</summary>
    Task<SijilResult<NoteImage>> AddImageAsync(Guid noteId, string contentType, string data, CancellationToken cancellationToken = default);

    Task<SijilResult<Note>> RemoveImageAsync(Guid noteId, Guid imageId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Note>> GetArchivedAsync(CancellationToken cancellationToken = default);

    /// <summary>Brings an archived note back.</summary>
    Task<SijilResult<Note>> RestoreAsync(Guid noteId, CancellationToken cancellationToken = default);
}
