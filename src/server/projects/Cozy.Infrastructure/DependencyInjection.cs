namespace Cozy;

using Cozy.Features.Artists;
using Cozy.Features.Feed;
using Cozy.Features.Gigs;
using Cozy.Features.Identity;
using Cozy.Features.Marketplace;
using Cozy.Features.Ticketing;
using Cozy.Features.Venues;
using Cozy.Platform.Persistence;

public static class InfrastructureDependencyInjection
{
  public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
  {
    var connectionString = configuration.GetConnectionString("Cozy")
      ?? throw new InvalidOperationException("ConnectionStrings:Cozy is not configured");

    services.AddDbContext<CozyDbContext>(options =>
      options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure()));

    services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<CozyDbContext>());

    services.AddScoped<IUserStore, UserStore>();
    services.AddScoped<IVenueStore, VenueStore>();
    services.AddScoped<IArtistStore, ArtistStore>();
    services.AddScoped<IGigStore, GigStore>();
    services.AddScoped<IPostStore, PostStore>();
    services.AddScoped<ITicketStore, TicketStore>();
    services.AddScoped<IListingStore, ListingStore>();

    return services;
  }
}
