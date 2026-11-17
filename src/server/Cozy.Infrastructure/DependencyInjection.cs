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

    services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<CozyDbContext>());
    services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));

    return services;
  }
}
