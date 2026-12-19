using System.Diagnostics.CodeAnalysis;

namespace Sijil.Core.Results;

/// <summary>
/// Factory helpers for <see cref="SijilResult{T}"/>.
/// </summary>
public static class SijilResult
{
    public static SijilResult<T> Success<T>(T value)
        => SijilResult<T>.Success(value);

    public static SijilResult<T> Failed<T>(string message)
        => SijilResult<T>.Failed(message);

    public static SijilResult<T> Failed<T>(Exception exception)
        => SijilResult<T>.Failed(exception);
}

/// <summary>
/// Represents the outcome of an operation: either a value, or a reason it failed.
/// Expected failures travel as results; exceptions are kept for bugs.
/// </summary>
/// <typeparam name="T">The type of the value on success.</typeparam>
public sealed class SijilResult<T>
{
    private SijilResult(bool isSucceeded, T? value, string? message, Exception? exception)
    {
        IsSucceeded = isSucceeded;
        Value = value;
        Message = message;
        Exception = exception;
    }

    /// <summary>Whether the operation succeeded. When true, <see cref="Value"/> is set.</summary>
    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Message))]
    public bool IsSucceeded { get; }

    /// <summary>Whether the operation failed. When true, <see cref="Message"/> explains why.</summary>
    [MemberNotNullWhen(true, nameof(Message))]
    [MemberNotNullWhen(false, nameof(Value))]
    public bool IsFailed => !IsSucceeded;

    public T? Value { get; }

    public string? Message { get; }

    public Exception? Exception { get; }

    public static SijilResult<T> Success(T value)
        => new(true, value, null, null);

    public static SijilResult<T> Failed(string message)
        => new(false, default, message, null);

    public static SijilResult<T> Failed(Exception exception)
        => new(false, default, exception.Message, exception);

    /// <summary>
    /// Transforms the value when succeeded, and carries the failure through untouched otherwise.
    /// </summary>
    public SijilResult<TOut> Map<TOut>(Func<T, TOut> map)
    {
        if (IsSucceeded)
            return SijilResult<TOut>.Success(map(Value));

        return Exception is null
            ? SijilResult<TOut>.Failed(Message)
            : SijilResult<TOut>.Failed(Exception);
    }

    public static implicit operator SijilResult<T>(T value)
        => Success(value);

    public override string ToString()
        => IsSucceeded ? $"Success({Value})" : $"Failed({Message})";
}
