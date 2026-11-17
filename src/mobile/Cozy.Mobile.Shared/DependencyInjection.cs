namespace Cozy.Mobile.Shared;

using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Shared.Auth;

public static class DependencyInjection
{
  /// <summary>Registers the API client, secure token storage and the bearer handler.</summary>
  public static IServiceCollection AddCozyMobile(this IServiceCollection services, Action<MobileOptions> configure)
  {
    var options = new MobileOptions();
    configure(options);

    services.AddSingleton(options);
    services.AddSingleton<IAuthStore, SecureAuthStore>();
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
