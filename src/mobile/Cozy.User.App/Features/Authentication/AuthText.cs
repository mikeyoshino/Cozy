namespace Cozy.User.App.Features.Authentication;

using System.Globalization;
using System.Resources;

public static class AuthText
{
  private static readonly ResourceManager Resources = new("Cozy.User.App.Features.Authentication.AuthStrings", typeof(AuthText).Assembly);

  public static string Email => Get("auth.field.email");
  public static string Phone => Get("auth.field.phone");
  public static string Identifier => Get("auth.field.identifier");
  public static string Otp => Get("auth.field.otp");
  public static string Password => Get("auth.field.password");
  public static string NewPasswordHint => Get("auth.helper.password.new");
  public static string IdentifierHint => Get("auth.helper.identifier");
  public static string SignupPhoneHint => Get("auth.helper.phone.signup");
  public static string TitleIdentifier => Get("auth.title.identifier");
  public static string TitleLogin => Get("auth.title.login");
  public static string TitleSignupEmail => Get("auth.title.signup.email");
  public static string TitleSignupPhone => Get("auth.title.signup.phone");
  public static string TitleOtp => Get("auth.title.otp");
  public static string SubtitleIdentifier => Get("auth.subtitle.identifier");
  public static string SubtitleLogin => Get("auth.subtitle.login");
  public static string SubtitleSignup => Get("auth.subtitle.signup");
  public static string PlaceholderIdentifier => Get("auth.placeholder.identifier");
  public static string PlaceholderEmail => Get("auth.placeholder.email");
  public static string PlaceholderPhone => Get("auth.placeholder.phone");
  public static string PlaceholderPassword => Get("auth.placeholder.password");
  public static string PlaceholderOtp => Get("auth.placeholder.otp");
  public static string ShowPassword => Get("auth.password.show");
  public static string HidePassword => Get("auth.password.hide");
  public static string Back => Get("auth.button.back");
  public static string Change => Get("auth.button.change");
  public static string Continue => Get("auth.button.continue");
  public static string Login => Get("auth.button.login");
  public static string SignUp => Get("auth.button.signup");
  public static string SignUpEmail => Get("auth.button.signup.email");
  public static string SignUpPhone => Get("auth.button.signup.phone");
  public static string SubmitEmail => Get("auth.button.submit.email");
  public static string SendCode => Get("auth.button.send.code");
  public static string VerifyCode => Get("auth.button.verify");
  public static string ResendCode => Get("auth.button.resend");
  public static string Retry => Get("auth.button.retry");
  public static string RetryTitle => Get("auth.state.retry.title");
  public static string Checking => Get("auth.state.checking");
  public static string RetryMessageDefault => Get("auth.state.retry.message.default");
  public static string ProfileSignedOut => Get("auth.profile.signed_out");
  public static string ProfileSession => Get("auth.profile.session");
  public static string ProfileLogout => Get("auth.profile.logout");

  public static string Get(string key) =>
    Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;

  public static string Format(string key, params object?[] arguments)
  {
    var format = Get(key);
    return arguments.Length == 0
      ? format
      : string.Format(CultureInfo.CurrentCulture, format, arguments);
  }
}
