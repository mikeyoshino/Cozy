using Cozy.Mobile.Core.Radar;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Shared;
using System.Globalization;
using System.Reflection;
using Cozy.User.App.Features.Feed;
using Cozy.User.App.Features.Profile;
using Cozy.User.App.Features.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MPowerKit.GoogleMaps;

namespace Cozy.User.App;

public static class MauiProgram
{
  public static MauiApp CreateMauiApp()
  {
    var culture = CultureInfo.GetCultureInfo("th-TH");
    CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = culture;
    CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = culture;
    var builder = MauiApp.CreateBuilder();

    builder
      .UseMauiApp<App>()
      // Registers the GoogleMap handler, the Android lifecycle hooks and the custom image sources.
      // The Android build reads its API key from AndroidManifest.xml; only the iOS build takes it here.
      .UseMPowerKitGoogleMaps(
#if IOS
        typeof(MauiProgram).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
          .FirstOrDefault(value => value.Key == "CozyIosMapsKey")?.Value ?? "REPLACE_WITH_GOOGLE_MAPS_API_KEY"
#endif
      )
      .ConfigureFonts(fonts =>
      {
        // Google Sans Flex (OFL 1.1), instantiated at static weights from the Google Fonts repo:
        // https://github.com/google/fonts/tree/main/ofl/googlesansflex — see docs/04-mobile-setup.md.
        // Three aliases so bold headings use the real Bold cut instead of a synthesised one; Thai glyphs
        // are absent from Google Sans on purpose and fall back to the Android system Thai font.
        fonts.AddFont("GoogleSans-Regular.ttf", "GoogleSans");
        fonts.AddFont("GoogleSans-Medium.ttf", "GoogleSansMedium");
        fonts.AddFont("GoogleSans-Bold.ttf", "GoogleSansBold");

        // Line icon set used by the tab bar and every icon button (see Resources/Styles/CozyIcons.xaml).
        fonts.AddFont("MaterialIconsOutlined-Regular.otf", "MaterialIcons");
      });

    builder.Services.AddCozyMobile(options =>
    {
      // Android emulator reaches the host machine through 10.0.2.2.
      options.BaseUrl = typeof(MauiProgram).Assembly.GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>()
        .FirstOrDefault(x => x.Key == "CozyApiBaseUrl")?.Value ?? "http://10.0.2.2:5080";
    });

    builder.Services.AddTransient<FeedViewModel>();
    // The radar view model holds the attached map surface for the single radar page, so one instance
    // must survive page re-creation; its AttachMap re-applies the state to whatever page is current.
    builder.Services.AddSingleton<RadarViewModel>();
    builder.Services.AddTransient<AuthFlowViewModel>(provider =>
      new AuthFlowViewModel(
        provider.GetRequiredService<ICozyApi>(),
        provider.GetRequiredService<AuthSessionManager>(),
        AuthText.Get,
        provider.GetService<TimeProvider>()));
    builder.Services.AddTransient<AuthPage>();
    builder.Services.AddTransient<AuthRootCoordinator>();
    builder.Services.AddTransient<ProfileViewModel>();
    builder.Services.AddTransient<ProfilePage>();
    builder.Services.AddTransient<ProfileEditorPage>();
    builder.Services.AddSingleton<Cozy.User.App.Features.Community.NativePushCoordinator>();
    builder.Services.AddSingleton<Cozy.Mobile.Core.Auth.ISignOutParticipant>(provider =>
      provider.GetRequiredService<Cozy.User.App.Features.Community.NativePushCoordinator>());

#if DEBUG
    builder.Logging.AddDebug();
#endif

    var app = builder.Build();
    ServiceHelper.Services = app.Services;

    return app;
  }
}
