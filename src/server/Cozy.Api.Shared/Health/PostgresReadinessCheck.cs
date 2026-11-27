namespace Cozy.Api.Shared.Health;

using System.Data.Common;
using Cozy.Observability;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

public sealed class PostgresReadinessCheck(Func<DbConnection> createConnection) : IHealthCheck
{
  public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
  {
    await using var connection = createConnection();
    await connection.OpenAsync(cancellationToken);
    await using var command = connection.CreateCommand();
    command.CommandText = "SELECT 1";
    await command.ExecuteScalarAsync(cancellationToken);
    return HealthCheckResult.Healthy();
  }

  public static void Add(IServiceCollection services, Func<DbConnection> createConnection) =>
    services.AddHealthChecks().AddCheck("postgresql", new PostgresReadinessCheck(createConnection),
      tags: [CozyHealth.ReadinessTag], timeout: TimeSpan.FromSeconds(3));
}
