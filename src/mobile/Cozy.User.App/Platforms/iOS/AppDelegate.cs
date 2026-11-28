using Foundation;

namespace Cozy.User.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	private SocialNotificationDelegate? notifications;
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	public override bool FinishedLaunching(UIKit.UIApplication application, NSDictionary? launchOptions)
	{
		var started = base.FinishedLaunching(application, launchOptions);
		notifications = new SocialNotificationDelegate();
		UserNotifications.UNUserNotificationCenter.Current.Delegate = notifications;
		if (launchOptions?[UIKit.UIApplication.LaunchOptionsRemoteNotificationKey] is NSDictionary payload) Receive(payload);
		return started;
	}

	private static void Receive(NSDictionary userInfo)
	{
		if (userInfo["conversationId"] is NSString value && Guid.TryParseExact(value.ToString(), "D", out var room))
			Cozy.Mobile.Shared.ServiceHelper.Get<Features.Community.NativePushCoordinator>().Receive(room);
	}

	public override void RegisteredForRemoteNotifications(UIKit.UIApplication application, NSData deviceToken)
	{
		base.RegisteredForRemoteNotifications(application, deviceToken);
		_ = Cozy.Mobile.Shared.ServiceHelper.Get<Features.Community.NativePushCoordinator>()
			.TokenAsync(Convert.ToHexStringLower(deviceToken.ToArray()));
	}

	public override void ReceivedRemoteNotification(UIKit.UIApplication application, NSDictionary userInfo)
	{
		base.ReceivedRemoteNotification(application, userInfo);
		Receive(userInfo);
	}

	private sealed class SocialNotificationDelegate : UserNotifications.UNUserNotificationCenterDelegate
	{
		public override void DidReceiveNotificationResponse(UserNotifications.UNUserNotificationCenter center,
			UserNotifications.UNNotificationResponse response, Action completionHandler)
		{
			Receive(response.Notification.Request.Content.UserInfo);
			completionHandler();
		}
	}
}
