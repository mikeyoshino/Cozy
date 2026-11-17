namespace Cozy.Infrastructure;

using Cozy.Infrastructure.Persistence;
using Cozy.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

public static class DependencyInjection
{
  public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
  {
    var connectionString = configuration.GetConnectionString("Cozy")
      ?? throw new InvalidOperationException("ConnectionStrings:Cozy is not configured");

    services.AddDbContext<CozyDbContext>(options =>
      options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure()));

    // One database surface for the handlers; a repository is only added when a query is
    // non-trivial — VenueRepository is the example.
    services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<CozyDbContext>());
    services.AddScoped<IVenueRepository, VenueRepository>();

    return services;
  }
}
