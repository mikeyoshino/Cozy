namespace Cozy.User.App;

using Cozy.Mobile.Shared;
using Cozy.Mobile.Shared.Location;
using Cozy.User.App.Features.Radar;
using Cozy.User.App.Features.Profile;

public partial class AppShell : Shell
{
  private readonly Lazy<RadarPage> _radar = new(() => new());

  public AppShell()
  {
    InitializeComponent();
    RadarTab.ContentTemplate = new DataTemplate(() => _radar.Value);
  }

  internal void RetireProfilePages()
  {
    foreach (var section in Items.SelectMany(item => item.Items))
    {
      foreach (var content in section.Items)
      {
        if (content.Content is ProfilePage profile) profile.Dispose();
        if (content.Content is Features.Community.SocialPage social) social.Retire();
      }
      foreach (var editor in section.Navigation.NavigationStack.OfType<ProfileEditorPage>())
        editor.Dispose();
      foreach (var social in section.Navigation.NavigationStack.Concat(section.Navigation.ModalStack).OfType<Features.Community.SocialPage>())
        social.Retire();
    }
  }

  internal void PrepareRadarDocument(Page feed)
  {
    Dispatcher.Dispatch(() =>
    {
      if (CurrentPage == feed && !_radar.IsValueCreated && Window is { Handler.MauiContext: { } context } window)
      {
        _ = PrepareNearbyLocationAsync(window);

      }
    });
  }

  private async Task PrepareNearbyLocationAsync(Window window)
  {
    using var stop = new CancellationTokenSource();
    void OnStopped(object? sender, EventArgs e) => stop.Cancel();
    void OnNavigating(object? sender, ShellNavigatingEventArgs e)
    {
      var route = e.Target.Location.OriginalString.TrimEnd('/').Split('/').LastOrDefault();
      if (route != "radar")
      {
        stop.Cancel();
      }
    }
    window.Stopped += OnStopped;
    Navigating += OnNavigating;
    try
    {
      await ServiceHelper.Get<MauiLocationProvider>().WarmIfGrantedAsync(stop.Token);
    }
    finally
    {
      window.Stopped -= OnStopped;
      Navigating -= OnNavigating;
    }
  }
}
