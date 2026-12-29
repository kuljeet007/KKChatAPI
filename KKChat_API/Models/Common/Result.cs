namespace KKChat_API.Models.Common;

/// <summary>
/// Functional Result type so services never throw exceptions for normal control flow.
/// </summary>
public sealed class Result<T>
{
    public bool IsSuccess { get; }
    public T? Value { get; }
    public ApiError? Error { get; }

    private Result(bool isSuccess, T? value, ApiError? error)
    {
        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    public static Result<T> Success(T value) => new(true, value, null);
    public static Result<T> Failure(ApiError error) => new(false, default, error);

    public TResult Match<TResult>(Func<T, TResult> onSuccess, Func<ApiError, TResult> onFailure) =>
        IsSuccess && Value is not null ? onSuccess(Value) : onFailure(Error ?? ApiError.Internal("UNKNOWN", "Unexpected error."));
}

public sealed class Result
{
    public bool IsSuccess { get; }
    public ApiError? Error { get; }

    private Result(bool isSuccess, ApiError? error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    public static Result Success() => new(true, null);
    public static Result Failure(ApiError error) => new(false, error);
}
