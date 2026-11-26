namespace Cozy.Mobile.Core.Api;

/// <summary>Client-side result of one API call: the envelope already unwrapped.</summary>
public sealed record ApiResult<T>(bool Success, T? Data, int Code, string? Message, IDictionary<string, string[]>? Errors)
{
  public int? HttpStatus { get; init; }

  public string? UserMessage => Success ? null : Cozy.Presentation.ThaiApiMessages.Translate(Message, "ไม่สามารถดำเนินการได้ กรุณาลองอีกครั้ง");

  public static ApiResult<T> Ok(T data) => new(true, data, 0, null, null);

  public static ApiResult<T> Fail(int code, string? message, IDictionary<string, string[]>? errors = null, int? httpStatus = null) =>
    new(false, default, code, message, errors) { HttpStatus = httpStatus };
}
