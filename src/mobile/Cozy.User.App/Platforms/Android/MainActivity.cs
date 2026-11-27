using Android.App;
using Android.Content.PM;
using Android.Content;
using Android.OS;

namespace Cozy.User.App;

[Activity(Theme = "@style/CozyLaunchTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryBrowsable, Intent.CategoryDefault],
  DataScheme = "cozy", DataHost = "booking")]
public class MainActivity : MauiAppCompatActivity
{
  protected override void OnCreate(Bundle? savedInstanceState)
  {
    base.OnCreate(savedInstanceState);
    OnBackPressedDispatcher.AddCallback(this, new PageBackCallback(this));
    ReceiveReturn(Intent);
  }

  private sealed class PageBackCallback(MainActivity activity) : AndroidX.Activity.OnBackPressedCallback(true)
  {
    public override void HandleOnBackPressed()
    {
      var page = Microsoft.Maui.Controls.Application.Current?.Windows
        .FirstOrDefault(window => ReferenceEquals(window.Handler?.PlatformView, activity))?.Page;
      if (page?.SendBackButtonPressed() == true)
      {
        return;
      }

      Enabled = false;
      try { activity.OnBackPressedDispatcher.OnBackPressed(); }
      finally { Enabled = true; }
    }
  }

  protected override void OnNewIntent(Intent? intent)
  {
    base.OnNewIntent(intent);
    ReceiveReturn(intent);
  }

  private static void ReceiveReturn(Intent? intent)
  {
    if (intent?.Action != Android.Content.Intent.ActionView || intent.Data is not { Scheme: "cozy", Host: "booking" } data ||
        !Guid.TryParseExact(data.Path?.Trim('/'), "D", out var bookingId))
    {
      return;
    }

    Features.Bookings.CheckoutRecovery.ReceiveReturn(bookingId);
  }
}
