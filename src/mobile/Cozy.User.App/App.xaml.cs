#if ANDROID
using Android.Views;
using Microsoft.Maui.ApplicationModel;
#endif

namespace Cozy.User.App;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Microsoft.Maui.Controls.Window CreateWindow(IActivationState? activationState)
	{
		return new Microsoft.Maui.Controls.Window(new AppShell());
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
	/// The mock is white paper from the status bar down, so the platform bar is whitened and its icons are
	/// switched to dark. The Android theme ships a purple primary colour; this is the app-project-only fix.
	/// </summary>
	private static void ApplyAndroidSystemBars()
	{
		if (Platform.CurrentActivity is not { Window: { } window })
		{
			return;
		}

#pragma warning disable CS0618, CA1422 // SetStatusBarColor/SystemUiVisibility are the only public colour APIs below API 35.
		window.SetStatusBarColor(Android.Graphics.Color.White);

		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			var light = (int)WindowInsetsControllerAppearance.LightStatusBars;
			window.InsetsController?.SetSystemBarsAppearance(light, light);
		}
		else if (OperatingSystem.IsAndroidVersionAtLeast(23))
		{
			window.DecorView.SystemUiVisibility = (StatusBarVisibility)SystemUiFlags.LightStatusBar;
		}
#pragma warning restore CS0618, CA1422
	}
#endif
}
