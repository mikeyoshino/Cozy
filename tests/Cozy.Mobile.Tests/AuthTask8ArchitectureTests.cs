namespace Cozy.Mobile.Tests;

using System.Xml.Linq;
using Xunit;

public sealed class AuthTask8ArchitectureTests
{
  private static string Read(string relative)
  {
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src"))) root = root.Parent;
    Assert.NotNull(root);
    var path = Path.Combine(root.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
    Assert.True(File.Exists(path), $"Missing auth source: {relative}");
    return File.ReadAllText(path);
  }

  private static Dictionary<string, string> ReadResourceValues(string relative)
  {
    var xml = Read(relative);
    var doc = XDocument.Parse(xml);
    var data = doc.Root?.Elements("data") ?? [];
    return data
      .Where(node => node.Attribute("name")?.Value is not null)
      .ToDictionary(
        node => node.Attribute("name")!.Value,
        node => node.Element("value")?.Value ?? string.Empty,
        StringComparer.Ordinal);
  }

  [Fact]
  public void Auth_feature_files_exist_with_logo_and_localization_resources()
  {
    Assert.Contains("<svg", Read("src/mobile/Cozy.User.App/Resources/Images/cozy_auth_logo.svg"));
    Assert.Contains("auth.title.login", Read("src/mobile/Cozy.User.App/Features/Authentication/AuthStrings.resx"));
    Assert.Contains("auth.title.login", Read("src/mobile/Cozy.User.App/Features/Authentication/AuthStrings.th.resx"));
    Assert.Contains("class AuthText", Read("src/mobile/Cozy.User.App/Features/Authentication/AuthText.cs"));
    Assert.Contains("class AuthBrand", Read("src/mobile/Cozy.User.App/Features/Authentication/AuthBrand.xaml.cs"));
    Assert.Contains("class AuthPage", Read("src/mobile/Cozy.User.App/Features/Authentication/AuthPage.xaml.cs"));
    Assert.Contains("class AuthBootstrapPage", Read("src/mobile/Cozy.User.App/Features/Authentication/AuthBootstrapPage.xaml.cs"));
    Assert.Contains("class AuthRootCoordinator", Read("src/mobile/Cozy.User.App/Features/Authentication/AuthRootCoordinator.cs"));
  }

  [Fact]
  public void Auth_page_uses_native_inputs_state_panels_and_required_automation_ids()
  {
    var xaml = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthPage.xaml");
    foreach (var control in new[] { "inputs:CozyText", "inputs:CozyEmail", "inputs:CozyPhone", "inputs:CozyPassword", "inputs:CozyOtp" })
      Assert.Contains(control, xaml);
    foreach (var state in new[] { "IsIdentifierStage", "IsEmailPasswordStage", "IsSignupEmailStage", "IsSignupPhoneStage", "IsOtpStage" })
      Assert.Contains($"Binding {state}", xaml);
    foreach (var id in new[]
             { "auth-identifier", "auth-password", "auth-email", "auth-phone", "auth-otp", "auth-continue", "auth-login", "auth-signup",
               "auth-email-tab", "auth-phone-tab", "auth-submit-email", "auth-send-code", "auth-verify", "auth-resend", "auth-back",
               "auth-change", "auth-error" })
      Assert.Contains($"AutomationId=\"{id}\"", xaml);
    Assert.Contains("Style=\"{StaticResource CozyAuthPrimaryAction}\"", xaml);
    Assert.Contains("<ScrollView", xaml);
    Assert.Contains("Padding=\"24", xaml);
    Assert.True(xaml.Split("AutomationId=\"auth-password\"").Length - 1 >= 2);
    Assert.Contains("AutomationId=\"auth-development-code\"", xaml);
  }

  [Fact]
  public void Auth_page_identifier_field_binds_errors_and_keeps_the_form_fill_capped()
  {
    var xaml = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthPage.xaml");
    var brand = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthBrand.xaml");

    Assert.Contains("ErrorText=\"{Binding IdentifierError}\"", xaml);
    Assert.Contains("MaximumWidthRequest=\"420\"", xaml);
    Assert.Contains("HorizontalOptions=\"Fill\"", xaml);
    Assert.Contains("HeightRequest=\"80\"", brand);
    Assert.Contains("FontSize=\"34\"", brand);
  }

  [Fact]
  public void Bootstrap_and_app_root_gate_shell_until_authenticated()
  {
    var app = Read("src/mobile/Cozy.User.App/App.xaml.cs");
    var bootstrapXaml = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthBootstrapPage.xaml");
    var bootstrap = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthBootstrapPage.xaml.cs");
    var coordinator = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthRootCoordinator.cs");
    var program = Read("src/mobile/Cozy.User.App/MauiProgram.cs");

    Assert.DoesNotContain("new AppShell()", app);
    Assert.Contains("AuthRootCoordinator", app);
    Assert.Contains("SessionRestoreState.Authenticated", coordinator);
    Assert.Contains("new AppShell()", coordinator);
    Assert.Contains("StartupSplash", bootstrap);
    Assert.Contains("AutomationId=\"auth-retry\"", bootstrapXaml);
    Assert.Contains("new AuthFlowViewModel", program);
    Assert.Contains("AuthText.Get", program);
  }

  [Fact]
  public void Root_coordinator_creates_pages_on_window_dispatcher_and_revalidates_expected_tokens()
  {
    var coordinator = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthRootCoordinator.cs");

    Assert.Contains("ShowAppShellAsync(string expectedToken", coordinator);
    Assert.Contains("if (!string.Equals(token, expectedToken, StringComparison.Ordinal))", coordinator);
    Assert.Contains("next = _services.GetRequiredService<AuthPage>();", coordinator);
    Assert.Contains("_bootstrapPage = new AuthBootstrapPage();", coordinator);
    Assert.Contains("OnBootstrapAppearing", coordinator);
    Assert.DoesNotContain("_suspendedShell", coordinator);
    Assert.DoesNotContain("reuseSuspendedShell", coordinator);
    Assert.DoesNotContain("_window.Page = _bootstrapPage;\r\n    _ = RestoreAndRouteAsync();", coordinator);
  }

  [Fact]
  public void Profile_no_longer_contains_demo_phone_or_one_click_sign_in()
  {
    var vm = Read("src/mobile/Cozy.User.App/Features/Profile/ProfileViewModel.cs");
    var page = Read("src/mobile/Cozy.User.App/Features/Profile/ProfilePage.xaml");

    Assert.DoesNotContain("+66811111111", vm);
    Assert.DoesNotContain("VerifyOtpCommand", vm);
    Assert.DoesNotContain("RequestOtpCommand", vm);
    Assert.DoesNotContain("SignInCommand", vm);
    Assert.DoesNotContain("Keyboard=\"Telephone\"", page);
    Assert.Contains("AutomationId=\"auth-logout\"", page);
  }

  [Fact]
  public void Night_sign_in_uses_root_gate_and_does_not_depend_on_legacy_profile_login_members()
  {
    var nightSignIn = Read("src/mobile/Cozy.User.App/Features/Bookings/NightSignIn.cs");
    Assert.DoesNotContain("ProfileViewModel", nightSignIn);
    Assert.DoesNotContain("PhoneNumber", nightSignIn);
    Assert.DoesNotContain("SignInAsync", nightSignIn);
    Assert.Contains("AuthRootCoordinator.RequestAuthGateAsync", nightSignIn);
    Assert.Contains("return false;", nightSignIn);
  }

  [Fact]
  public void Checkout_recovery_keeps_pending_returns_until_an_authenticated_shell_page_exists()
  {
    var booking = Read("src/mobile/Cozy.User.App/Features/Bookings/BookingDetailPage.cs");
    var feed = Read("src/mobile/Cozy.User.App/Features/Feed/FeedPage.xaml.cs");
    Assert.Contains("_returned = id;", booking);
    Assert.Contains("TryGetActiveShellPage", booking);
    Assert.DoesNotContain("Shell.Current?.CurrentPage", booking);
    Assert.Contains("ClearReturnedIfCurrent", booking);
    Assert.DoesNotContain("var redirect = _returned;\r\n      _returned = null;", booking);
    Assert.Contains("redirect is Guid returnedForNotFound && returnedForNotFound == id", booking);
    Assert.DoesNotContain("redirect is Guid returned && returned == id", booking);
    Assert.Contains(
      "await load;\r\n      if (!ct.IsCancellationRequested)\r\n      {\r\n        await Bookings.CheckoutRecovery.RestoreAsync(this);",
      feed);
  }

  [Fact]
  public void Root_replacement_disconnects_retired_native_handlers_before_context_disposal()
  {
    var code = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthRootCoordinator.cs");
    Assert.Contains("private void SetRootPage(Page page)", code);
    Assert.Contains("previous.Handler?.DisconnectHandler()", code);
    Assert.Contains("retiredShell.Items.Clear()", code);
  }

  [Fact]
  public void Android_root_retirement_removes_only_owned_shell_fragments_before_disconnect()
  {
    var coordinator = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthRootCoordinator.cs");
    Assert.Contains("AuthShellRetirement.RemoveFragments", coordinator);
    Assert.True(coordinator.IndexOf("AuthShellRetirement.RemoveFragments", StringComparison.Ordinal)
      < coordinator.IndexOf("previous.Handler?.DisconnectHandler()", StringComparison.Ordinal));
    var android = Read("src/mobile/Cozy.User.App/Platforms/Android/AuthShellRetirement.cs");
    Assert.Contains("ReferenceEquals", android);
    Assert.Contains("ShellItem.Parent, shell", android);
    Assert.Contains("transaction.Remove(fragment)", android);
    Assert.Contains("CommitNowAllowingStateLoss", android);
  }

  [Fact]
  public void Auth_form_width_tracks_available_page_width_instead_of_its_shortest_stage_text()
  {
    var xaml = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthPage.xaml");
    var code = Read("src/mobile/Cozy.User.App/Features/Authentication/AuthPage.xaml.cs");
    Assert.Contains("WidthRequest=\"{Binding Source={x:Reference RootPage}, Path=FormWidth}\"", xaml);
    Assert.Contains("OnSizeAllocated", code);
    Assert.Contains("FormWidth", code);
  }

  [Fact]
  public void Auth_static_resources_are_defined_in_merged_application_dictionaries()
  {
    var styles = string.Join("\n", new[] { "CozyColors", "CozyIcons", "CozyStyles", "CozyInputStyles" }
      .Select(name => Read($"src/mobile/Cozy.User.App/Resources/Styles/{name}.xaml")));
    var keys = System.Text.RegularExpressions.Regex.Matches(styles, "x:Key=\"([^\"]+)\"")
      .Select(match => match.Groups[1].Value).ToHashSet();
    foreach (var page in new[] { "AuthPage", "AuthBrand", "AuthBootstrapPage" })
    {
      var source = Read($"src/mobile/Cozy.User.App/Features/Authentication/{page}.xaml");
      foreach (System.Text.RegularExpressions.Match reference in
        System.Text.RegularExpressions.Regex.Matches(source, "\\{StaticResource ([^}]+)\\}"))
        Assert.Contains(reference.Groups[1].Value, keys);
    }
  }

  [Fact]
  public void Checkout_return_surfaces_secure_storage_errors_without_consuming_pending_intent()
  {
    var booking = Read("src/mobile/Cozy.User.App/Features/Bookings/BookingDetailPage.cs");
    Assert.Contains("catch (AuthStoreException)", booking);
    Assert.Contains("AuthText.Get(\"auth.error.storage.failed\")", booking);
    Assert.Contains("DisplayAlertAsync", booking);
    var ownership = booking[booking.IndexOf("private async Task<bool> VerifyOwnerAsync()", StringComparison.Ordinal)..];
    ownership = ownership[..ownership.IndexOf("private async Task HandleAsync", StringComparison.Ordinal)];
    Assert.Contains("catch (AuthStoreException)", ownership);
    Assert.Contains("Status = AuthText.Get(\"auth.error.storage.failed\")", ownership);
  }

  [Fact]
  public void Auth_localization_resources_keep_neutral_english_and_thai_translation_keys_in_sync()
  {
    var neutral = ReadResourceValues("src/mobile/Cozy.User.App/Features/Authentication/AuthStrings.resx");
    var thai = ReadResourceValues("src/mobile/Cozy.User.App/Features/Authentication/AuthStrings.th.resx");

    Assert.Equal("Sign in or sign up", neutral["auth.title.identifier"]);
    Assert.Equal("Enter your email or phone number to continue.", neutral["auth.subtitle.identifier"]);
    Assert.Equal("เข้าสู่ระบบหรือสมัครสมาชิก", thai["auth.title.identifier"]);
    Assert.Equal("กรอกอีเมลหรือเบอร์โทรเพื่อดำเนินการต่อ", thai["auth.subtitle.identifier"]);
    Assert.Equal(neutral.Keys.OrderBy(key => key), thai.Keys.OrderBy(key => key));
  }
}
