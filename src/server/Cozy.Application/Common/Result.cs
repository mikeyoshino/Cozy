namespace Cozy.Application.Common;

/// <summary>
/// Success-or-error return type for every handler. Return <see cref="ApiError"/> directly and the
/// implicit conversion builds the failed result; the endpoint turns it into the response envelope.
/// </summary>
public readonly struct Result<T>
{
  private Result(T? value, ApiError? error)
  {
    Value = value;
    Error = error;
  }

  public T? Value { get; }

  public ApiError? Error { get; }

  public bool IsSuccess => Error is null;

  public static Result<T> Ok(T value) => new(value, null);

  public static Result<T> Fail(ApiError error) => new(default, error);

  public static implicit operator Result<T>(T value) => Ok(value);

  public static implicit operator Result<T>(ApiError error) => Fail(error);
}
