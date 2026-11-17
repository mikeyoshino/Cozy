namespace Cozy.Platform.Http;

using System.Net;
using Cozy.Platform.Kernel;
using Cozy.Platform.Validation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

/// <summary>Single place where every exception becomes an RFC 7807 response.</summary>
public sealed class CozyExceptionHandler(ILogger<CozyExceptionHandler> logger) : IExceptionHandler
{
  public async ValueTask<bool> TryHandleAsync(
    HttpContext httpContext,
    Exception exception,
    CancellationToken cancellationToken)
  {
    var (status, code, detail, errors) = exception switch
    {
      CozyValidationException validation => (
        (int)HttpStatusCode.BadRequest,
        "validation_error",
        "One or more validation errors occurred.",
        validation.ToDictionary()),
      DomainException domain => (
        (int)HttpStatusCode.Conflict,
        domain.Code,
        domain.Message,
        null),
      _ => ((int)HttpStatusCode.InternalServerError, "server_error", "Unexpected error.", null)
    };

    if (status >= 500)
    {
      logger.LogError(exception, "Unhandled exception for {Path}", httpContext.Request.Path);
    }

    var problemDetails = new ProblemDetails
    {
      Status = status,
      Title = code,
      Detail = detail,
      Instance = httpContext.Request.Path
    };

    problemDetails.Extensions["code"] = code;

    if (errors is not null)
    {
      problemDetails.Extensions["errors"] = errors;
    }

    httpContext.Response.StatusCode = status;
    await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);

    return true;
  }
}
