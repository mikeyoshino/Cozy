namespace Cozy.Api.Shared.Controllers;

using Microsoft.AspNetCore.Mvc;

/// <summary>Thin base: handlers return <see cref="Result{T}"/> and the envelope is applied here.</summary>
public abstract class ApiControllerBase : ControllerBase
{
  protected IActionResult ToActionResult<T>(Result<T> result)
  {
    if (!result.IsSuccess && result.Error is { Status: 429, RetryAfterSeconds: > 0 } error)
      Response.Headers.RetryAfter = error.RetryAfterSeconds.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    return result.IsSuccess
      ? Ok(ApiResponse<T>.Ok(result.Value!))
      : StatusCode(result.Error!.Status, ApiResponse<T>.Fail(result.Error));
  }
}
