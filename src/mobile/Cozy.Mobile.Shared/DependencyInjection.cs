namespace Cozy.Mobile.Shared;

using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Realtime;
using Cozy.Mobile.Core.Profiles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Cozy.Mobile.Shared.Auth;
using Cozy.Mobile.Shared.Location;

public static class DependencyInjection
{
  /// <summary>Registers the API client, secure token storage, bearer handler and device location provider.</summary>
  public static IServiceCollection AddCozyMobile(this IServiceCollection services, Action<MobileOptions> configure)
  {
    var options = new MobileOptions();
    configure(options);

    services.AddSingleton(options);
    services.AddSingleton<Cozy.Mobile.Core.Feed.PublicImageCache>();
    services.AddSingleton<IVenueUpdates>(provider =>
      new VenueUpdates(new Uri(options.BaseUrl), provider.GetRequiredService<ILogger<VenueUpdates>>()));
    services.AddSingleton<MauiLocationProvider>();
    services.AddSingleton<ILocationProvider>(provider => provider.GetRequiredService<MauiLocationProvider>());
    services.AddSingleton<IAuthStore, SecureAuthStore>();
    services.TryAddSingleton(TimeProvider.System);
    services.TryAddSingleton<Func<string, string>>(_ => static key => key);
    services.AddSingleton<AuthSessionManager>();
    services.AddTransient<AuthFlowViewModel>();
    services.AddTransient<ProfileEditorViewModel>();
    services.AddTransient<ProfileCompletionCoordinator>();
    services.AddTransient<BearerTokenHandler>();

    services
      .AddHttpClient<CozyApi>(client =>
      {
        client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
        client.Timeout = options.Timeout;
      })
      .AddHttpMessageHandler<BearerTokenHandler>();
    services.AddTransient<ICozyApi>(provider => provider.GetRequiredService<CozyApi>());
    services.AddTransient<IProfilesApi>(provider => provider.GetRequiredService<CozyApi>());
    services.AddTransient<ISocialApi>(provider => provider.GetRequiredService<CozyApi>());
    services.AddSingleton<Cozy.Mobile.Core.Social.ISendJournalStorage, Social.MauiSendJournalStorage>();
    services.AddSingleton<Cozy.Mobile.Core.Social.SendJournal>();
    services.AddSingleton<Cozy.Mobile.Core.Social.SocialSender>();
    services.AddSingleton<Cozy.Mobile.Core.Social.SocialSession>(provider =>
      new(provider.GetRequiredService<IAuthStore>(), new Uri(options.BaseUrl), provider.GetRequiredService<ILogger<Cozy.Mobile.Core.Social.SocialSession>>()));

    return services;
  }
}
