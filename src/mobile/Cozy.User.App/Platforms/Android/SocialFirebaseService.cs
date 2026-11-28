namespace Cozy.User.App;

using Android.App;
using Android.Content;
using Firebase.Messaging;
using Cozy.Mobile.Shared;
using Cozy.User.App.Features.Community;

[Service(Exported = false)]
[IntentFilter(["com.google.firebase.MESSAGING_EVENT"])]
public sealed class SocialFirebaseService : FirebaseMessagingService
{
  public override void OnNewToken(string token)
  {
    base.OnNewToken(token);
    _ = ServiceHelper.Get<NativePushCoordinator>().TokenAsync(token);
  }
  public override void OnMessageReceived(RemoteMessage message)
  {
    base.OnMessageReceived(message);
    if (!message.Data.TryGetValue("conversationId", out var raw) || !Guid.TryParseExact(raw, "D", out var room)) return;
    var manager = (NotificationManager?)GetSystemService(NotificationService);
    if (manager is null) return;
    if (OperatingSystem.IsAndroidVersionAtLeast(26))
      manager.CreateNotificationChannel(new NotificationChannel("cozy_social_private", "Private messages", NotificationImportance.Default));
    var intent = new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
    intent.PutExtra("conversationId", room.ToString("D"));
    var flags = PendingIntentFlags.UpdateCurrent;
    if (OperatingSystem.IsAndroidVersionAtLeast(23)) flags |= PendingIntentFlags.Immutable;
    var pending = PendingIntent.GetActivity(this, 0, intent, flags);
    using var builder = new AndroidX.Core.App.NotificationCompat.Builder(this, "cozy_social_private");
    builder.SetSmallIcon(Resource.Mipmap.appicon);
    builder.SetContentTitle("Cozy");
    builder.SetContentText("You have a new message.");
    builder.SetVisibility((int)NotificationVisibility.Private);
    builder.SetAutoCancel(true);
    builder.SetContentIntent(pending);
    using var notification = builder.Build();
    manager.Notify(1001, notification);
  }
}
