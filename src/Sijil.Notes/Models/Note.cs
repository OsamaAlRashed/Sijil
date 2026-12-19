using Sijil.Quran.Models;

namespace Sijil.Notes.Models;

/// <summary>
/// A note as it stands after replaying its events.
/// </summary>
public sealed record Note(
    Guid Id,
    string Title,
    string Body,
    IReadOnlyList<string> Tags,
    AyahRef? Ayah,
    bool IsPinned,
    bool IsArchived,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>Notes without tags wait in the inbox until they're sorted.</summary>
    public bool IsInInbox => Tags.Count == 0 && !IsArchived;
}
