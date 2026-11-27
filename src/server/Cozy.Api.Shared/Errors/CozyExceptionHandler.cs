namespace Cozy.Api.Shared.Errors;

using System.Net;
using Cozy.Domain.Common;
using Cozy.Application.Common.Behaviors;
using Cozy.Observability;
using Microsoft.AspNetCore.Diagnostics;

/// <summary>Maps every exception to the shared envelope so the mobile app sees one shape.</summary>
public sealed class CozyExceptionHandler(ILogger<CozyExceptionHandler> logger) : IExceptionHandler
{
  public async ValueTask<bool> TryHandleAsync(
    HttpContext httpContext,
    Exception exception,
    CancellationToken cancellationToken)
  {
    (ApiError Error, IDictionary<string, string[]>? Errors) failure = exception switch
    {
      Cozy.Application.Features.Feed.FeedException feed => (feed.Error, null),
      Cozy.Application.Features.Promotions.CommerceException commerce => (commerce.Error, commerce.Fields),
      Microsoft.EntityFrameworkCore.DbUpdateException { InnerException: System.Data.Common.DbException { SqlState: "23P01" } }
        or System.Data.Common.DbException { SqlState: "23P01" } =>
        (ApiError.From(CommonErrorCode.Conflict, "The selected time overlaps another session on the same stage or at the same table."), null),
      Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException =>
        (ApiError.From(CommonErrorCode.Conflict, "The item changed. Reload before retrying."), null),
      CozyValidationException validation =>
        (ApiError.From(CommonErrorCode.ValidationFailed), validation.ToDictionary()),
      DomainException domain =>
        (DomainErrors.ToApiError(domain), null),
      _ =>
        (ApiError.From(CommonErrorCode.Unexpected), null)
    };

    if (failure.Error.Status >= (int)HttpStatusCode.InternalServerError)
    {
      ExceptionTelemetry.RecordRequest(httpContext, logger, exception);
    }

    httpContext.Response.StatusCode = failure.Error.Status;

    var response = failure.Errors is null
      ? ApiResponse<object>.Fail(failure.Error)
      : ApiResponse<object>.Fail(failure.Error, failure.Errors);

    await httpContext.Response.WriteAsJsonAsync(response, cancellationToken);

    return true;
  }
}
