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
    ReceiveReturn(Intent);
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
