namespace Sijil.Core.Exceptions;

/// <summary>
/// Thrown at startup when an event type is declared wrongly. This is a programming error, not a runtime failure.
/// </summary>
public sealed class InvalidEventTypeException(string message) : Exception(message);
