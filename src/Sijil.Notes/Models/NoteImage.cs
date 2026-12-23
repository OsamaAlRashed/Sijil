namespace Sijil.Notes.Models;

/// <summary>A picture attached to a note, kept in the event log (so it syncs with everything else).</summary>
/// <param name="Id">Identifies the picture within its note.</param>
/// <param name="ContentType">The picture's MIME type, such as <c>image/jpeg</c>.</param>
/// <param name="Data">The image bytes, base64-encoded.</param>
public sealed record NoteImage(Guid Id, string ContentType, string Data)
{
    /// <summary>Largest picture accepted, after the app shrinks it.</summary>
    public const int MaxBytes = 3 * 1024 * 1024;

    public string DataUrl => $"data:{ContentType};base64,{Data}";
}
