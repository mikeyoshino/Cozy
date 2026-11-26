namespace Cozy.User.App;

using Cozy.Mobile.Shared;
using Cozy.Mobile.Shared.Location;
using Cozy.User.App.Features.Radar;

public partial class AppShell : Shell
{
  private readonly Lazy<RadarPage> _radar = new(() => new());

  public AppShell()
  {
    InitializeComponent();
    RadarTab.ContentTemplate = new DataTemplate(() => _radar.Value);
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
