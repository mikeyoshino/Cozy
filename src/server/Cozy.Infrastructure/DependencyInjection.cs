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
    services.AddScoped<ISocialTransactionLocks, PostgresSocialTransactionLocks>();
    services.AddScoped<Cozy.Application.Features.Chat.IConversationRouting, Features.Chat.PostgresConversationRouting>();
    services.AddScoped<Cozy.Application.Features.Chat.IConversationAccess, Features.Chat.PostgresConversationAccess>();
    services.AddScoped<Cozy.Application.Features.Chat.IChatHistoryQuery, Features.Chat.PostgresChatHistoryQuery>();
    services.AddScoped<Cozy.Application.Features.Chat.IChatReceipts, Features.Chat.PostgresChatReceipts>();
    services.AddScoped<Cozy.Application.Features.Chat.ISocialOutbox, Features.Chat.PostgresSocialOutbox>();
    services.AddScoped<ISocialRecovery, Features.Chat.PostgresSocialRecovery>();
    services.AddScoped<Cozy.Application.Features.Chat.Safety.ISocialSafety, Features.Chat.PostgresSocialSafety>();
    services.AddScoped<Cozy.Application.Features.Push.IPushProvider, Features.Push.SocialPushProvider>();
    services.AddScoped<Cozy.Application.Features.Push.ISocialPush, Features.Push.PostgresSocialPush>();
    services.AddScoped<Features.Push.PostgresPushDeviceRevocation>();
    services.AddScoped<Features.Chat.PostgresSocialEvidence>();
    services.AddScoped<Features.Media.PublicProfilePhotoRetry>();
    services.AddScoped<Cozy.Application.Features.Parties.IPartyCommands, Features.Parties.PostgresPartyCommands>();
    services.AddScoped<Cozy.Application.Features.Parties.IPartyQueries, Features.Parties.PostgresPartyQueries>();
    services.AddScoped<Cozy.Application.Features.Chat.IAttachmentAccess, Features.Chat.PostgresAttachmentAccess>();
    services.AddScoped<Cozy.Application.Features.Chat.ISocialWriteQuota, Features.Chat.PostgresSocialWriteQuota>();
    services.AddOptions<Features.Chat.SocialWriteQuotaOptions>()
      .Bind(configuration.GetSection("Chat:Quotas"))
      .Validate(options => options.SendLimit > 0 && options.IntroLimit > 0 && options.UploadLimit > 0,
        "Chat quota limits must be positive finite integers.")
      .ValidateOnStart();
    services.AddScoped<Cozy.Application.Features.Profiles.IProfileDiscovery, Features.Profiles.PostgresProfileDiscovery>();
    services.AddScoped<IClubRoleRepository, ClubRoleRepository>();
    services.AddScoped<ICommerceRepository, CommerceRepository>();
    services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<CozyDbContext>());
    services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));

    return services;
  }
}
