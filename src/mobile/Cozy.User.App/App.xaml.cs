#if ANDROID
using Android.Views;
using Microsoft.Maui.ApplicationModel;
#endif
using Cozy.Mobile.Shared;
using Cozy.User.App.Features.Authentication;

namespace Cozy.User.App;

public partial class App : Application
{
  private readonly List<AuthRootCoordinator> _coordinators = [];

  public App()
  {
    InitializeComponent();
    UserAppTheme = AppTheme.Dark;
  }

  protected override Microsoft.Maui.Controls.Window CreateWindow(IActivationState? activationState)
  {
    var coordinator = ServiceHelper.Get<AuthRootCoordinator>();
    var window = coordinator.CreateWindow();
    _coordinators.Add(coordinator);
    window.Destroying += (_, _) =>
    {
      coordinator.Dispose();
      _coordinators.Remove(coordinator);
    };
    return window;
  }

  protected override void OnStart()
  {
    base.OnStart();

#if ANDROID
    ApplyAndroidSystemBars();
#endif
  }

#if ANDROID
  /// <summary>
  /// Keep system icons legible over the dark application background.
  /// </summary>
  private static void ApplyAndroidSystemBars()
  {
    if (Platform.CurrentActivity is not { Window: { } window })
    {
      return;
    }

#pragma warning disable CS0618, CA1422 // SetStatusBarColor/SystemUiVisibility are the only public colour APIs below API 35.
    window.SetStatusBarColor(Android.Graphics.Color.Rgb(16, 16, 16));

    if (OperatingSystem.IsAndroidVersionAtLeast(30))
    {
      var light = (int)WindowInsetsControllerAppearance.LightStatusBars;
      window.InsetsController?.SetSystemBarsAppearance(0, light);
    }
    else if (OperatingSystem.IsAndroidVersionAtLeast(23))
    {
      var flags = (int)window.DecorView.SystemUiVisibility;
      var mask = (int)SystemUiFlags.LightStatusBar;
      window.DecorView.SystemUiVisibility = (StatusBarVisibility)(flags & ~mask);
    }
#pragma warning restore CS0618, CA1422
  }
#endif
}
