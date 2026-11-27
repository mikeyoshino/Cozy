namespace Cozy.Mobile.Shared;

using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Realtime;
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
    services.AddTransient<BearerTokenHandler>();

    services
      .AddHttpClient<ICozyApi, CozyApi>(client =>
      {
        client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
        client.Timeout = options.Timeout;
      })
      .AddHttpMessageHandler<BearerTokenHandler>();

    return services;
  }
}
