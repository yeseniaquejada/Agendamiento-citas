namespace Agendamiento.Application.Common;

/// <summary>Expected failure with a stable code (for logic) and a Spanish message (for the UI).</summary>
public sealed record Error(string Code, string Message)
{
    public static readonly Error None = new(string.Empty, string.Empty);
}

/// <summary>Outcome of a use case. Expected failures ("slot just taken") are values, not exceptions.</summary>
public class Result
{
    protected Result(bool isSuccess, Error error)
    {
        if (isSuccess == (error != Error.None))
        {
            throw new ArgumentException("A success has no error and a failure needs one.", nameof(error));
        }

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public Error Error { get; }

#pragma warning disable CA2225 // Named alternative is Result.Failure(error).
    public static implicit operator Result(Error error) => Failure(error);
#pragma warning restore CA2225

    public static Result Success() => new(true, Error.None);

    public static Result Failure(Error error) => new(false, error);

    public static Result<T> Success<T>(T value) => new(value, true, Error.None);

    public static Result<T> Failure<T>(Error error) => new(default, false, error);
}

public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, bool isSuccess, Error error) : base(isSuccess, error) => _value = value;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("A failed result has no value.");

#pragma warning disable CA2225, CA1000 // Named alternative is Result.Failure<T>(error).
    public static implicit operator Result<T>(Error error) => Failure<T>(error);

    public static implicit operator Result<T>(T value) => Success(value);
#pragma warning restore CA2225, CA1000
}
