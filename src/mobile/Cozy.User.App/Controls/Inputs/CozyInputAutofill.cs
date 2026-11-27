namespace Cozy.User.App.Controls.Inputs;

public enum CozyAutofillIntent { Username, Email, Phone, CurrentPassword, NewPassword, OneTimeCode }

public static class CozyInputAutofill
{
  public static void Apply(Entry editor, CozyAutofillIntent intent)
  {
#if ANDROID
    if (editor.Handler?.PlatformView is Android.Widget.EditText native)
    {
      native.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
      if (OperatingSystem.IsAndroidVersionAtLeast(26))
      {
        native.ImportantForAutofill = Android.Views.ImportantForAutofill.Yes;
        native.SetAutofillHints(intent switch
        {
          CozyAutofillIntent.Email => "emailAddress",
          CozyAutofillIntent.Phone => "phoneNumber",
          CozyAutofillIntent.CurrentPassword => "password",
          CozyAutofillIntent.NewPassword => "newPassword",
          CozyAutofillIntent.OneTimeCode => "smsOTPCode",
          _ => "username"
        });
      }
    }
#elif IOS || MACCATALYST
    if (editor.Handler?.PlatformView is UIKit.UITextField native)
      native.TextContentType = intent switch
      {
        CozyAutofillIntent.Email => UIKit.UITextContentType.EmailAddress,
        CozyAutofillIntent.Phone => UIKit.UITextContentType.TelephoneNumber,
        CozyAutofillIntent.CurrentPassword => UIKit.UITextContentType.Password,
        CozyAutofillIntent.NewPassword => UIKit.UITextContentType.NewPassword,
        CozyAutofillIntent.OneTimeCode => UIKit.UITextContentType.OneTimeCode,
        _ => UIKit.UITextContentType.Username
      };
#endif
  }
}
