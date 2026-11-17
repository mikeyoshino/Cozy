namespace Cozy;

using Cozy.Features.Artists;
using Cozy.Features.Feed;
using Cozy.Features.Gigs;
using Cozy.Features.Identity;
using Cozy.Features.Marketplace;
using Cozy.Features.Ticketing;
using Cozy.Features.Venues;
using Cozy.Platform.Identity;
using Cozy.Platform.Logging;
using Cozy.Platform.Persistence;
using Cozy.Platform.Validation;
using FluentValidation;

/// <summary>Composition root for the single API project: pipeline, persistence, ports.</summary>
public static class DependencyInjection
{
  public static IServiceCollection AddServer(this IServiceCollection services, IConfiguration configuration)
  {
    services.AddMediatR(configurationBuilder =>
    {
      configurationBuilder.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
      configurationBuilder.AddOpenBehavior(typeof(LoggingBehavior<,>));
      configurationBuilder.AddOpenBehavior(typeof(ValidationBehavior<,>));
    });

    // Validators live next to the request they validate, in the contracts assembly.
    services.AddValidatorsFromAssembly(typeof(Platform.Http.Result<>).Assembly, includeInternalTypes: true);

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

    services.AddScoped<ICurrentUser, CurrentUser>();
    services.AddSingleton<ITokenService, TokenService>();

    return services;
  }
}
