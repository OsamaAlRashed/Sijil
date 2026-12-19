namespace Sijil.Core.Events;

/// <summary>
/// Marks a record as a fact that can be written to the event log.
/// Every implementation must also carry a <see cref="SijilEventAttribute"/> that gives it a stable name.
/// </summary>
/// <remarks>
/// Events are facts in the past tense (PrayerMarked, NoteCaptured). Never rename or remove one
/// that has shipped: old logs on Drive still contain it. Add a new version instead.
/// </remarks>
public interface ISijilEvent;
