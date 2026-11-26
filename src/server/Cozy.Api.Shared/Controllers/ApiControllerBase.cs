namespace Cozy.Api.Shared.Controllers;

using Microsoft.AspNetCore.Mvc;

/// <summary>Thin base: handlers return <see cref="Result{T}"/> and the envelope is applied here.</summary>
public abstract class ApiControllerBase : ControllerBase
{
  protected IActionResult ToActionResult<T>(Result<T> result)
  {
    return result.IsSuccess
      ? Ok(ApiResponse<T>.Ok(result.Value!))
      : StatusCode(result.Error!.Status, ApiResponse<T>.Fail(result.Error));
  }
}
