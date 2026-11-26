namespace Cozy.Mobile.Tests;
using Xunit;

public sealed class NativeMapArchitectureTests
{
  [Fact]
  public void Mobile_source_and_packaged_resources_do_not_depend_on_a_browser_ui()
  {
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src")))
    {
      root = root.Parent;
    }
    Assert.NotNull(root);
    var mobile = Path.Combine(root.FullName, "src", "mobile");
    var files = Directory.EnumerateFiles(mobile, "*", SearchOption.AllDirectories)
      .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj"));
    foreach (var path in files)
    {
      Assert.DoesNotContain(Path.GetExtension(path), new[] { ".html", ".css", ".js" });
      if (Path.GetExtension(path) is not (".cs" or ".xaml" or ".csproj"))
      {
        continue;
      }
      var source = File.ReadAllText(path);
      foreach (var forbidden in new[] { "WebView", "HybridWebView", "BlazorWebView", "EvaluateJavaScript", "AddJavascriptInterface" })
      {
        Assert.DoesNotContain(forbidden, source);
      }
    }
  }

  [Fact]
  public void Startup_is_a_native_view()
  {
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src"))) { root = root.Parent; }
    var path = Path.Combine(root!.FullName, "src/mobile/Cozy.User.App/Features/Startup");
    Assert.True(File.Exists(Path.Combine(path, "StartupSplash.xaml")));
    Assert.DoesNotContain("WebView", string.Join("", Directory.GetFiles(path, "*.cs").Select(File.ReadAllText)));
  }

  [Fact]
  public void Radar_has_no_browser_host_or_camera_bridge()
  {
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src")))
    {
      root = root.Parent;
    }
    Assert.NotNull(root);
    var app = Path.Combine(root.FullName, "src/mobile/Cozy.User.App");
    Assert.DoesNotContain("WebView", File.ReadAllText(Path.Combine(app, "Features/Radar/RadarPage.xaml")));
    Assert.False(File.Exists(Path.Combine(app, "Platforms/Android/RadarCameraBridge.cs")));
  }
}
