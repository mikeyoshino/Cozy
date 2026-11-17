namespace Cozy.Platform.Http;

public static class ResultExtensions
{
  /// <summary>Turns a handler result into the shared response envelope.</summary>
  public static IResult ToHttpResult<T>(this Result<T> result) =>
    result.IsSuccess
      ? Results.Json(ApiResponse<T>.Ok(result.Value!), statusCode: StatusCodes.Status200OK)
      : Results.Json(ApiResponse<T>.Fail(result.Error!), statusCode: result.Error!.Status);
}
