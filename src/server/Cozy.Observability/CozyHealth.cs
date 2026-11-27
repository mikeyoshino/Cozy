namespace Cozy.Observability;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Diagnostics.HealthChecks;

public static class CozyHealth
{
  public const string ReadinessTag = "ready";

  public static void MapCozyHealth(this IEndpointRouteBuilder endpoints)
  {
    endpoints.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = static _ => false })
      .AllowAnonymous();
    endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
      Predicate = static registration => registration.Tags.Contains(ReadinessTag),
      ResultStatusCodes =
      {
        [HealthStatus.Degraded] = 503
      }
    }).AllowAnonymous();
  }
}
