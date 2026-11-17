using Cozy.Mobile.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cozy.Store.App;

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
      options.BaseUrl = "http://10.0.2.2:5080";
    });

#if DEBUG
    builder.Logging.AddDebug();
#endif

    var app = builder.Build();
    ServiceHelper.Services = app.Services;

    return app;
  }
}
