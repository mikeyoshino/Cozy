namespace Cozy.User.App.Features.Startup;

public sealed partial class StartupSplash : ContentView
{
  private readonly EmblemDrawing drawing = new();
  private readonly IDispatcherTimer timer;
  private readonly long started = System.Diagnostics.Stopwatch.GetTimestamp();

  public StartupSplash()
  {
    InitializeComponent();
    Tagline.Text = new System.Resources.ResourceManager("Cozy.User.App.Features.Startup.StartupStrings", typeof(StartupSplash).Assembly).GetString("Tagline");
    Emblem.Drawable = drawing;
    for (var i = 0; i < 5; i++)
    {
      Equalizer.Add(new BoxView { Color = Color.FromArgb("#ff354f"), WidthRequest = 3, HeightRequest = 8, CornerRadius = 2, VerticalOptions = LayoutOptions.Center });
    }
    timer = Dispatcher.CreateTimer();
    timer.Interval = TimeSpan.FromMilliseconds(33);
    timer.Tick += (_, _) =>
    {
      drawing.Seconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds;
      Emblem.Invalidate();
      for (var i = 0; i < Equalizer.Children.Count; i++)
      {
        ((BoxView)Equalizer.Children[i]).HeightRequest = 5 + 14 * (0.5 + 0.5 * Math.Sin(drawing.Seconds * 7 + i));
      }
    };
    Loaded += (_, _) => timer.Start();
    Unloaded += (_, _) => timer.Stop();
  }

  public async Task ShowUntilReadyAsync(Task initialLoad)
  {
    try
    {
      await Task.WhenAll(Task.Delay(1150), Task.WhenAny(initialLoad, Task.Delay(4000)));
      if (IsLoaded)
      {
        await this.FadeToAsync(0, 350);
      }
    }
    finally
    {
      timer.Stop();
    }
  }

  private sealed class EmblemDrawing : IDrawable
  {
    public double Seconds { get; set; }
    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
      canvas.SaveState();
      canvas.Translate(dirtyRect.Width / 2, dirtyRect.Height / 2);
      canvas.StrokeSize = 1;
      canvas.StrokeColor = Color.FromArgb("#30c72d41");
      canvas.DrawCircle(0, 0, 66);
      canvas.DrawCircle(0, 0, 58);
      canvas.SaveState();
      canvas.Rotate((float)(Seconds * 60));
      canvas.StrokeColor = Color.FromArgb("#ff6a7b");
      canvas.DrawArc(-66, -66, 132, 132, 35, 125, false, false);
      canvas.FillColor = Color.FromArgb("#ffdce0");
      canvas.FillCircle(54, -38, 2);
      canvas.RestoreState();
      canvas.StrokeColor = Color.FromArgb("#ff3c58");
      canvas.StrokeSize = 9;
      canvas.StrokeLineCap = LineCap.Round;
      canvas.DrawArc(-23, -23, 46, 46, 45, 315, false, false);
      canvas.FillColor = Color.FromArgb("#ff405b");
      canvas.FillCircle(19, 0, 4);
      canvas.RestoreState();
    }
  }
}
