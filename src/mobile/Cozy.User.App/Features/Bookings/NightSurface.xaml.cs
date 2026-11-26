namespace Cozy.User.App.Features.Bookings;

using CommunityToolkit.Mvvm.Input;
using Cozy.Contracts.Features.Bookings;
using static NightUi;

public partial class NightSurface : ContentView
{
  internal static readonly Color Red = Color.FromArgb("#ff4655");
  internal static readonly Color Muted = Color.FromArgb("#b1a4b1");
  internal static readonly Color Panel = Color.FromArgb("#252126");
  private readonly Dictionary<string, (object? State, View View)> elements = [];
  private readonly HashSet<string> active = [];
  private int position;
  private string page = "";
  private Grid? curtain;
  private Func<Task> backAction = () => Task.CompletedTask;
  private Func<Task> footAction = () => Task.CompletedTask;

  public NightSurface()
  {
    InitializeComponent();
    Back.Command = new AsyncRelayCommand(() => Run(backAction));
    Primary.Command = new AsyncRelayCommand(() => Run(footAction));
  }
  internal void Begin(string screen, string title, Func<Task> back, string? subtitle = null)
  {
    if (page != screen)
    {
      page = screen; elements.Clear(); Rows.Clear(); CloseOverlay(); _ = Scroll.ScrollToAsync(0, 0, false);
    }
    Header.IsVisible = !string.IsNullOrEmpty(title); TitleLabel.Text = title; Subtitle.Text = subtitle; Subtitle.IsVisible = !string.IsNullOrWhiteSpace(subtitle);
    backAction = back; Footer.IsVisible = false; active.Clear(); position = 0;
  }

  internal void Row(string key, object? state, Func<View> create)
  {
    active.Add(key);
    if (!elements.TryGetValue(key, out var element) || !Equals(element.State, state))
    {
      if (element.View is not null)
      {
        Rows.Remove(element.View);
      }

      element = (state, create()); elements[key] = element;
    }
    if (Rows.Children.IndexOf(element.View) != position)
    {
      Rows.Remove(element.View); Rows.Insert(position, element.View);
    }
    position++;
  }

  internal void End()
  {
    foreach (var key in elements.Keys.Where(k => !active.Contains(k)).ToArray())
    {
      Rows.Remove(elements[key].View); elements.Remove(key);
    }
  }
  internal void Sticky(string text, string button, Func<Task> action, bool enabled = true)
  {
    Footer.IsVisible = true; FootText.Text = text; Primary.Text = button; Primary.IsEnabled = enabled; Primary.Opacity = enabled ? 1 : 0.45; footAction = action;
  }
  internal static Label Label(string? text, double size = 14, bool bold = false, Color? color = null) =>
    new() { Text = text, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, TextColor = color ?? Colors.White, VerticalTextAlignment = TextAlignment.Center };
  internal static Button Button(string text, Func<Task> action, bool enabled = true, bool selected = false)
  {
    return new Button
    {
      Text = text,
      Command = new AsyncRelayCommand(() => Run(action)),
      IsEnabled = enabled,
      FontSize = 13,
      CornerRadius = 16,
      Padding = new Thickness(12, 6),
      TextColor = Colors.White,
      BackgroundColor = selected ? Red : Panel
    };
  }
  internal static async Task Run(Func<Task> action)
  {
    try { await action(); }
    catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
    {
      if (Shell.Current.CurrentPage is { } p)
      {
        await p.DisplayAlertAsync(T("TryAgain"), T("NetworkError"), T("Close"));
      }
    }
  }
  internal static VerticalStackLayout Stack(params View[] views)
  {
    var stack = new VerticalStackLayout { Spacing = 7 };
    foreach (var view in views)
    {
      stack.Add(view);
    }

    return stack;
  }
  internal static Border Card(View body) => new()
  {
    Padding = 14,
    BackgroundColor = Panel,
    Stroke = Color.FromArgb("#39323b"),
    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 15 },
    Content = body
  };
  internal static Grid Pair(View left, View right)
  {
    var grid = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
    grid.Add(left); grid.Add(right, 1); return grid;
  }
  internal static View Money(BookingMoney money, bool full = true)
  {
    var stack = Stack();
    var table = money.Basis is BookingPriceBasis.FixedPackage or BookingPriceBasis.MinimumSpend;
    void AmountLine(string key, decimal amount) => stack.Add(Pair(Label(T(key), 13, false, Muted), Label(Amount(amount, money.Currency), 14, key == "PayNow")));
    if (!full || money.Basis != BookingPriceBasis.Admission)
    {
      AmountLine(money.Basis.ToString(), money.BasisAmount);
    }

    if (table)
    {
      AmountLine("Deposit", money.Deposit);
    }

    if (full) { AmountLine("Fee", money.Fee); AmountLine("PayNow", money.PayNow); }
    if (table)
    {
      AmountLine("VenueBalance", money.VenueBalance);
    }

    return stack;
  }

  private View? historyBackground;
  private (string?, string?) backdropContent;
  internal void HistoryBackdrop(string? title, string? text, Func<Task> dismiss)
  {
    if (historyBackground is not null && backdropContent == (title, text))
    {
      return;
    }

    if (historyBackground is not null)
    {
      Host.Remove(historyBackground);
    }

    backdropContent = (title, text);
    var background = new Grid { BackgroundColor = Color.FromArgb("#19171d") };
    if (title is not null)
    {
      background.Add(Stack(Label(T("AllSet"), 12, true, Red), Label(title, 24, true), Label(text)));
    }
    else
    {
      background.Add(new Image
      {
        Aspect = Aspect.AspectFill,
        Opacity = 0.38,
        Source = ImageSource.FromStream(_ => FileSystem.OpenAppPackageFileAsync("radar/scene.png"))
      });
    }

    var tap = new TapGestureRecognizer(); tap.Tapped += async (_, _) => await Run(dismiss); background.GestureRecognizers.Add(tap);
    Host.Insert(0, background); historyBackground = background;
    Sheet.Margin = new Thickness(0, 130, 0, 0); Sheet.BackgroundColor = Color.FromArgb("#201d22");
    Back.Text = "\uE5CD";
  }

  internal bool CloseOverlay()
  {
    if (curtain is null)
    {
      return false;
    }

    Host.Remove(curtain); curtain = null; return true;
  }
  internal void Overlay(string title, View content)
  {
    CloseOverlay(); curtain = new Grid { ZIndex = 100, RowDefinitions = { new(new GridLength(1, GridUnitType.Star)), new(new GridLength(3, GridUnitType.Star)) }, BackgroundColor = Color.FromArgb("#a0000000") };
    var dismiss = new BoxView { Color = Colors.Transparent }; var tap = new TapGestureRecognizer();
    tap.Tapped += (_, _) => CloseOverlay(); dismiss.GestureRecognizers.Add(tap); curtain.Add(dismiss);
    var inner = Stack(Pair(Label(title, 20, true), Button("×", () => { CloseOverlay(); return Task.CompletedTask; })), content);
    curtain.Add(new Border
    {
      Content = new ScrollView { Content = inner },
      Padding = 18,
      StrokeThickness = 0,
      BackgroundColor = Panel,
      StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(24, 24, 0, 0) }
    }, 0, 1);
    Host.Add(curtain);
  }
}
