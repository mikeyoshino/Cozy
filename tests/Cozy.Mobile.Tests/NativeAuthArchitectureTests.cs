namespace Cozy.Mobile.Tests;

using Xunit;

public sealed class NativeAuthArchitectureTests
{
  private static string Read(string relative)
  {
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src"))) root = root.Parent;
    Assert.NotNull(root);
    var path = Path.Combine(root.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
    Assert.True(File.Exists(path), $"Missing native auth source: {relative}");
    return File.ReadAllText(path);
  }

  [Theory]
  [InlineData("CozyText")]
  [InlineData("CozyEmail")]
  [InlineData("CozyPhone")]
  [InlineData("CozyPassword")]
  [InlineData("CozyOtp")]
  public void Inputs_share_the_native_field_shell(string name)
  {
    var source = Read($"src/mobile/Cozy.User.App/Controls/Inputs/{name}.cs");
    Assert.Contains($"{name} : CozyField", source);
    Assert.DoesNotContain("WebView", source);
  }

  [Fact]
  public void Fields_use_scalable_central_tokens_without_changing_legacy_styles()
  {
    var styles = Read("src/mobile/Cozy.User.App/Resources/Styles/CozyInputStyles.xaml");
    foreach (var key in new[] { "CozyInputFontSize", "CozyInputLabelFontSize", "CozyInputMinimumHeight",
      "CozyInputEntry", "CozyInputBorder", "CozyInputLabel", "CozyAuthPrimaryAction" })
      Assert.Contains($"x:Key=\"{key}\"", styles);
    Assert.Contains("GoogleSansMedium", styles);
    Assert.Contains("GoogleSans", styles);
    Assert.Contains("FontAutoScalingEnabled", styles);
    Assert.Contains("Property=\"HeightRequest\" Value=\"-1\"", styles);
    Assert.Contains("CozyInputStyles.xaml", Read("src/mobile/Cozy.User.App/App.xaml"));
    var shell = Read("src/mobile/Cozy.User.App/Controls/Inputs/CozyField.cs");
    Assert.Contains("new Entry", shell);
    Assert.Contains("BindingMode.TwoWay", shell);
    foreach (var name in new[] { "ReadOnlyProperty", "MaxLengthProperty", "ReturnCommandProperty",
      "ErrorTextProperty", "HelperTextProperty", "AutofillProperty" })
      Assert.Contains(name, shell);
  }

  [Fact]
  public void Password_and_otp_keep_native_editor_and_autofill_intent()
  {
    var password = Read("src/mobile/Cozy.User.App/Controls/Inputs/CozyPassword.cs");
    Assert.Contains("CursorPosition", password);
    Assert.Contains("SelectionLength", password);
    Assert.Contains("propertyName == nameof(Text)", password);
    Assert.Contains("string.IsNullOrEmpty(Text)", password);
    Assert.DoesNotContain("MaxLength = 128", password);
    var otp = Read("src/mobile/Cozy.User.App/Controls/Inputs/CozyOtp.cs");
    Assert.Contains("MaxLength = 6", otp);
    var autofill = Read("src/mobile/Cozy.User.App/Controls/Inputs/CozyInputAutofill.cs");
    foreach (var intent in new[] { "Username", "Email", "Phone", "CurrentPassword", "NewPassword", "OneTimeCode" })
      Assert.Contains(intent, autofill);
    Assert.Contains("SetAutofillHints", autofill);
  }
}
