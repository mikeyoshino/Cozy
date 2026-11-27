namespace Cozy.Infrastructure;

using Cozy.Infrastructure.Persistence;
using Cozy.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

public static class DependencyInjection
{
  public static IServiceCollection AddAuthenticationInfrastructure(this IServiceCollection services)
  {
    services.AddSingleton<IUserPasswordHasher, Features.Identity.IdentityUserPasswordHasher>();
    services.AddSingleton<IOtpCodeVerifier, Features.Identity.OtpCodeVerifier>();
    services.AddScoped<AuthTransactionLocks>();
    services.AddScoped<IEmailAuthService, Features.Identity.EmailAuthService>();
    services.AddScoped<IOtpAuthService, Features.Identity.OtpAuthService>();
    return services;
  }

  public static IServiceCollection AddMediaWorkerInfrastructure(this IServiceCollection services, IConfiguration configuration)
  {
    services.AddDbContext<CozyDbContext>(options => options.UseNpgsql(
      configuration.GetConnectionString("Cozy") ?? throw new InvalidOperationException("ConnectionStrings:Cozy is not configured"),
      npgsql => npgsql.EnableRetryOnFailure()));
    services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<CozyDbContext>());
    services.AddScoped<IFeedTransactionLocks, PostgresFeedTransactionLocks>();
    services.AddSingleton<IFileStorage, Features.Media.LocalFileStorage>();
    return services;
  }

  public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
  {
    var connectionString = configuration.GetConnectionString("Cozy")
      ?? throw new InvalidOperationException("ConnectionStrings:Cozy is not configured");

    services.AddDbContext<CozyDbContext>(options =>
      options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure()));

    services.AddSingleton(TimeProvider.System);
    services.AddScoped<IFeedTransactionLocks, PostgresFeedTransactionLocks>();
    services.AddSingleton<IFileStorage, Features.Media.LocalFileStorage>();
    services.AddScoped<Features.Media.MediaService>();
    services.AddScoped<IVenueBookingProfile, Features.Venues.VenueBookingProfileReader>();
    services.AddSingleton<Features.Artists.ArtistImageStore>();
    services.AddSingleton<Cozy.Application.Features.Gigs.IArtistImageReader>(provider =>
      provider.GetRequiredService<Features.Artists.ArtistImageStore>());
    services.AddScoped<Cozy.Application.Features.Gigs.IScheduleService, Features.Gigs.ScheduleService>();
    services.AddScoped<Features.Promotions.CommerceService>();
    services.AddScoped<IRegularTicketSales>(provider => provider.GetRequiredService<Features.Promotions.CommerceService>());
    services.AddScoped<IPublicOffers>(provider => provider.GetRequiredService<Features.Promotions.CommerceService>());
    services.AddScoped<Features.VenueMemberships.ClubTeamService>();
    services.AddScoped<IClubTeamService>(provider => provider.GetRequiredService<Features.VenueMemberships.ClubTeamService>());
    services.AddScoped<IClubAccess>(provider => provider.GetRequiredService<IClubTeamService>());
    services.AddScoped<ITransactionLocks, PostgresTransactionLocks>();
    services.AddScoped<IClubRoleRepository, ClubRoleRepository>();
    services.AddScoped<ICommerceRepository, CommerceRepository>();
    services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<CozyDbContext>());
    services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));

    return services;
  }
}
