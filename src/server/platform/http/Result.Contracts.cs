namespace Cozy.Platform.Http;

/// <summary>
/// Explicit success-or-problem return type for every handler (replaces the OneOf package the
/// TimeWarp reference uses — see ADR-0002). Return <see cref="ApiProblem"/> directly and let the
/// implicit conversion build the failure result.
/// </summary>
public readonly struct Result<T>
{
  private Result(T? value, ApiProblem? problem)
  {
    Value = value;
    Problem = problem;
  }

  public T? Value { get; }

  public ApiProblem? Problem { get; }

  public bool IsSuccess => Problem is null;

  public static Result<T> Ok(T value) => new(value, null);

  public static Result<T> Fail(ApiProblem problem) => new(default, problem);

  public static implicit operator Result<T>(T value) => Ok(value);

  public static implicit operator Result<T>(ApiProblem problem) => Fail(problem);
}
