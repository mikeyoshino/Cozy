namespace Cozy.Mobile.Core.Api;

/// <summary>Client-side result of one API call: the envelope already unwrapped.</summary>
public sealed record ApiResult<T>(bool Success, T? Data, int Code, string? Message, IDictionary<string, string[]>? Errors)
{
  public static ApiResult<T> Ok(T data) => new(true, data, 0, null, null);

  public static ApiResult<T> Fail(int code, string? message, IDictionary<string, string[]>? errors = null) =>
    new(false, default, code, message, errors);
}
