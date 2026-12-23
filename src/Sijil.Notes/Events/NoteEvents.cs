using Sijil.Core.Events;
using Sijil.Quran.Models;

namespace Sijil.Notes.Events;

[SijilEvent("notes.captured")]
public sealed record NoteCaptured(Guid NoteId, string Title, string Body, IReadOnlyList<string> Tags, AyahRef? Ayah) : ISijilEvent;

[SijilEvent("notes.edited")]
public sealed record NoteEdited(Guid NoteId, string Title, string Body, IReadOnlyList<string> Tags) : ISijilEvent;

[SijilEvent("notes.pinned")]
public sealed record NotePinned(Guid NoteId, bool IsPinned) : ISijilEvent;

[SijilEvent("notes.archived")]
public sealed record NoteArchived(Guid NoteId) : ISijilEvent;

/// <summary>An archived note brought back.</summary>
[SijilEvent("notes.restored")]
public sealed record NoteRestored(Guid NoteId) : ISijilEvent;

/// <summary>A picture pasted or picked into a note. <paramref name="Data"/> is base64.</summary>
[SijilEvent("notes.image_added")]
public sealed record NoteImageAdded(Guid NoteId, Guid ImageId, string ContentType, string Data) : ISijilEvent;

[SijilEvent("notes.image_removed")]
public sealed record NoteImageRemoved(Guid NoteId, Guid ImageId) : ISijilEvent;
