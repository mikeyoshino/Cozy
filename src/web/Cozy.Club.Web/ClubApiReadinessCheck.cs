namespace Cozy.Club.Web;

using System.Net;
using Microsoft.Extensions.Diagnostics.HealthChecks;

internal sealed class ClubApiReadinessCheck(IHttpClientFactory clients) : IHealthCheck
{
  internal const string Client = "ClubApiReadiness";

  public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
  {
    using var client = clients.CreateClient(Client);
    using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative),
      HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    return response.StatusCode == HttpStatusCode.OK ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
  }
}
