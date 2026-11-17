namespace Cozy.Application.Common;

public sealed class ApiResponse<T> : BaseResponse
{
  [System.Text.Json.Serialization.JsonPropertyOrder(4)]
  public T? Data { get; init; }

  public static ApiResponse<T> Ok(T data) => new() { Success = true, Data = data };

  public static ApiResponse<T> Fail(ApiError error) => new()
  {
    Success = false,
    Code = error.Code,
    Message = error.Message
  };

  public static ApiResponse<T> Fail(ApiError error, IDictionary<string, string[]> errors) => new()
  {
    Success = false,
    Code = error.Code,
    Message = error.Message,
    Errors = errors
  };
}
