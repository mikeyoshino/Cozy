using Cozy.Mobile.Shared;
using Microsoft.Extensions.DependencyInjection;
using Cozy.User.App.Features.Feed;
using Cozy.User.App.Features.Profile;
using Cozy.User.App.Features.Radar;
using Microsoft.Extensions.Logging;

namespace Cozy.User.App;

public static class MauiProgram
{
  public static MauiApp CreateMauiApp()
  {
    var builder = MauiApp.CreateBuilder();

    builder
      .UseMauiApp<App>()
      .ConfigureFonts(fonts =>
      {
        fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
        fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
      });

    builder.Services.AddCozyMobile(options =>
    {
      // Android emulator reaches the host machine through 10.0.2.2.
      options.BaseUrl = "http://10.0.2.2:5080";
    });

    builder.Services.AddTransient<FeedViewModel>();
    builder.Services.AddTransient<RadarViewModel>();
    builder.Services.AddTransient<ProfileViewModel>();

#if DEBUG
    builder.Logging.AddDebug();
#endif

    var app = builder.Build();
    ServiceHelper.Services = app.Services;

    return app;
  }
}
