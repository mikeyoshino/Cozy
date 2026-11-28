namespace Cozy.User.App.Controls;

using Cozy.User.App.Animations;

/// <summary>
/// The app's premium floating bottom navigation: a dark capsule with a soft elevation, five icon +
/// label items, and a charcoal pill that slides between the active item. It replaces the stock Shell tab
/// bar (hidden in <c>AppShell.xaml</c>); navigation still goes through Shell absolute routes.
/// </summary>
/// <remarks>
/// <para>
/// The bar is a per-page bottom overlay rather than a Shell-level control, so the active pill cannot
/// animate while the navigation framework swaps pages. Instead every instance shares
/// <see cref="s_lastActiveIndex"/>: when a page appears, its bar starts the pill at the tab the user
/// just left and slides it to the new tab, which reads as one continuous pill moving across tabs.
/// </para>
/// <para>
/// Every motion reuses the <see cref="CozyMotion"/> tokens (Fast for press feedback and overlay
/// fades, Base for the pill slide, Enter/Exit/Soft easings) and is cancel-safe: a newer slide or
/// visibility change supersedes an in-flight one and the stale await completes without side effects.
/// </para>
/// </remarks>
public partial class CozyTabBar : ContentView
{
  /// <summary>Bar routes, in visual order; they match the Shell tab routes.</summary>
  private static readonly string[] Routes = ["feed", "radar", "community", "marketplace", "profile"];
  public static readonly BindableProperty BookingShortcutProperty = BindableProperty.Create(
    nameof(BookingShortcut), typeof(bool), typeof(CozyTabBar), false,
    propertyChanged: (view, _, value) =>
    {
      var bar = (CozyTabBar)view;
      if ((bool)value)
      {
        bar.MarketplaceLabel.Text = "การจอง";
        bar.MarketplaceIcon.Text = "\uE53F";
      }
    });
  public bool BookingShortcut { get => (bool)GetValue(BookingShortcutProperty); set => SetValue(BookingShortcutProperty, value); }

  private const double PillHeight = 46;

  /// <summary>Horizontal breathing room between the pill and its item column, per side.</summary>
  private const double PillInset = 12;

  private const double PressedScale = 0.94;

  private const double IconPeakScale = 1.07;

  /// <summary>How far the bar drops while fading out when an overlay takes over the screen.</summary>
  private const double HiddenOffset = 14;

  /// <summary>The tab the user just left, shared by every bar instance so the pill slides across pages.</summary>
  private static int s_lastActiveIndex;

  /// <summary>The Shell route the bar should reflect, e.g. <c>feed</c> or <c>radar</c>.</summary>
  public static readonly BindableProperty ActiveRouteProperty = BindableProperty.Create(
    nameof(ActiveRoute),
    typeof(string),
    typeof(CozyTabBar),
    Routes[0],
    propertyChanged: OnActiveRoutePropertyChanged);

  private readonly Label[] _icons;

  private readonly Label[] _labels;

  private int _activeIndex;

  private int _pillIndex;

  private int _pillVersion;

  private int _visibilityVersion;

  private int? _pendingFromIndex;

  private double _lastMeasuredWidth = -1;

  private bool _initialized;

  private bool _hidden;

  private bool _navigating;

  private Page? _page;

  public CozyTabBar()
  {
    InitializeComponent();

    _icons = [FeedIcon, RadarIcon, CommunityIcon, MarketplaceIcon, ProfileIcon];
    _labels = [FeedLabel, RadarLabel, CommunityLabel, MarketplaceLabel, ProfileLabel];

    _activeIndex = Math.Max(0, Array.IndexOf(Routes, ActiveRoute ?? Routes[0]));
    _pillIndex = _activeIndex;

    Items.SizeChanged += OnItemsSizeChanged;
    Loaded += OnLoaded;

    // A page created by Shell renders its first frame before the bar's first layout pass, so the pill
    // is pre-placed at the tab the user is leaving (estimated from the display width). Without this,
    // a cold first visit would show the bar with no pill for a frame before the slide begins.
    PlaceProvisionalPill();
  }

  /// <summary>The route the bar marks as active.</summary>
  public string ActiveRoute
  {
    get => (string)GetValue(ActiveRouteProperty);
    set => SetValue(ActiveRouteProperty, value);
  }

  /// <summary>
  /// Fades the bar out of the page (used while the radar sheet or radius modal owns the screen) and
  /// back in when the overlay closes. The control also leaves hit-testing while hidden.
  /// </summary>
  /// <param name="hidden">Whether the bar should be hidden.</param>
  /// <param name="animate">False to snap; used when a restored sheet is already open as the page appears.</param>
  public async Task SetHiddenAsync(bool hidden, bool animate = true)
  {
    if (_hidden == hidden)
    {
      return;
    }

    _hidden = hidden;
    var version = ++_visibilityVersion;

    if (hidden)
    {
      if (animate)
      {
        await Task.WhenAll(
          Bar.FadeToAsync(0, CozyMotion.Fast, CozyMotion.Soft),
          Bar.TranslateToAsync(0, HiddenOffset, CozyMotion.Fast, CozyMotion.Exit));
      }

      if (version != _visibilityVersion)
      {
        return;
      }

      Bar.CancelAnimations();
      Bar.Opacity = 1;
      Bar.TranslationY = 0;
      IsVisible = false;
      return;
    }

    IsVisible = true;

    if (animate)
    {
      Bar.CancelAnimations();
      Bar.Opacity = 0;
      Bar.TranslationY = HiddenOffset;

      await Task.WhenAll(
        Bar.FadeToAsync(1, CozyMotion.Fast, CozyMotion.Soft),
        Bar.TranslateToAsync(0, 0, CozyMotion.Fast, CozyMotion.Enter));
    }

    if (version != _visibilityVersion)
    {
      return;
    }

    Bar.CancelAnimations();
    Bar.Opacity = 1;
    Bar.TranslationY = 0;
    ApplySelectionVisuals(bounceActive: false);
  }

  private static void OnActiveRoutePropertyChanged(BindableObject bindable, object oldValue, object newValue) =>
    ((CozyTabBar)bindable).ApplyActiveRoute();

  private void ApplyActiveRoute()
  {
    var index = Array.IndexOf(Routes, ActiveRoute ?? Routes[0]);

    if (index < 0 || index == _activeIndex)
    {
      return;
    }

    _activeIndex = index;

    if (!_initialized)
    {
      // The first layout pass positions the pill once the bar has a measured width.
      return;
    }

    ApplySelectionVisuals(bounceActive: !_hidden);

    if (_hidden)
    {
      PlacePill();
      return;
    }

    SlidePillFrom(_pillIndex);
  }

  /// <summary>
  /// The page this bar belongs to. Appearing is raised every time a cached Shell page becomes
  /// current again, so the pill can pick up where the previous tab left it.
  /// </summary>
  private void OnLoaded(object? sender, EventArgs e) => AttachToPage();

  protected override void OnHandlerChanged()
  {
    base.OnHandlerChanged();
    AttachToPage();
  }

  private void AttachToPage()
  {
    if (FindPage() is not { } page || ReferenceEquals(page, _page))
    {
      return;
    }

    if (_page is not null)
    {
      _page.Appearing -= OnPageAppearing;
      _page.Disappearing -= OnPageDisappearing;
    }

    _page = page;
    _page.Appearing += OnPageAppearing;
    _page.Disappearing += OnPageDisappearing;
  }

  private Page? FindPage()
  {
    Element? element = this;

    while (element is not null)
    {
      if (element is Page page)
      {
        return page;
      }

      element = element.Parent;
    }

    return null;
  }

  private void OnPageAppearing(object? sender, EventArgs e)
  {
    var fromIndex = s_lastActiveIndex;
    s_lastActiveIndex = _activeIndex;

    if (!_initialized)
    {
      // Wait for the first layout pass, then start the pill at the tab the user just left.
      _pendingFromIndex = fromIndex;
      return;
    }

    if (_hidden)
    {
      PlacePill();
      ApplySelectionVisuals(bounceActive: false);
      return;
    }

    if (fromIndex != _activeIndex)
    {
      ApplySelectionVisuals(bounceActive: true);
      SlidePillFrom(fromIndex);
      return;
    }

    ApplySelectionVisuals(bounceActive: true);
  }

  private void OnPageDisappearing(object? sender, EventArgs e) => s_lastActiveIndex = _activeIndex;

  private void OnItemsSizeChanged(object? sender, EventArgs e)
  {
    if (Items.Width <= 0)
    {
      return;
    }

    if (_initialized && Math.Abs(Items.Width - _lastMeasuredWidth) < 0.5)
    {
      // Same width (a re-layout, not a resize): leave an in-flight pill slide alone.
      return;
    }

    var wasInitialized = _initialized;
    _initialized = true;
    _lastMeasuredWidth = Items.Width;

    if (!wasInitialized)
    {
      ApplySelectionVisuals(bounceActive: false);

      // A page that is being created for the first time can finish its first layout before the page's
      // Appearing event reaches this control, so the first layout also animates from the tab the user
      // just left (the Appearing path covers every later return to a cached page).
      var fromIndex = _pendingFromIndex ?? s_lastActiveIndex;
      _pendingFromIndex = null;
      s_lastActiveIndex = _activeIndex;

      if (fromIndex != _activeIndex && !_hidden)
      {
        ApplySelectionVisuals(bounceActive: true);
        SlidePillFrom(fromIndex);
        return;
      }

      PlacePill();
      return;
    }

    // Rotation or a display-size change: re-anchor without animating.
    PlacePill();
  }

  /// <summary>Places the pill under the active item with no horizontal offset.</summary>
  private void PlacePill()
  {
    if (Items.Width <= 0 || Items.Height <= 0)
    {
      return;
    }

    var (x, y, width, height) = PillGeometry(_activeIndex);
    _pillVersion++;
    ActivePill.CancelAnimations();
    ActivePill.TranslationX = 0;
    AbsoluteLayout.SetLayoutBounds(ActivePill, new Rect(x, y, width, height));
    _pillIndex = _activeIndex;
  }

  /// <summary>
  /// Best-effort pill placement before the bar is measured: it puts the pill under the tab the user is
  /// leaving so the first rendered frame already shows a pill, and the first layout pass then refines
  /// the geometry and starts the slide from there.
  /// </summary>
  private void PlaceProvisionalPill()
  {
    var pageWidth = Window?.Width ?? 0;

    if (pageWidth <= 0)
    {
      var display = DeviceDisplay.Current.MainDisplayInfo;
      pageWidth = display.Density > 0 ? display.Width / display.Density : 0;
    }

    // Bar width = page width − the bar's horizontal margins (15 each side) − its padding (6 each
    // side) − the hairline stroke. The estimate only has to survive one frame.
    var itemWidth = (pageWidth - 44) / Routes.Length;

    if (itemWidth <= 0)
    {
      return;
    }

    var width = Math.Clamp(itemWidth - PillInset, 32, 78);
    var fromIndex = s_lastActiveIndex;
    var x = (fromIndex * itemWidth) + ((itemWidth - width) / 2);
    var y = (64 - 2 - PillHeight) / 2;

    ActivePill.TranslationX = 0;
    AbsoluteLayout.SetLayoutBounds(ActivePill, new Rect(x, y, width, PillHeight));
    _pillIndex = fromIndex;
  }

  /// <summary>
  /// Starts the pill at <paramref name="fromIndex"/> and slides it to the active item. The bounds are
  /// placed at the target first and the offset is expressed as a translation, so no intermediate
  /// layout pass happens and the pill never jumps.
  /// </summary>
  private void SlidePillFrom(int fromIndex)
  {
    if (Items.Width <= 0 || Items.Height <= 0)
    {
      _pendingFromIndex = fromIndex;
      return;
    }

    if (fromIndex < 0 || fromIndex >= Routes.Length || fromIndex == _activeIndex)
    {
      PlacePill();
      return;
    }

    var (targetX, y, width, height) = PillGeometry(_activeIndex);
    var (startX, _, _, _) = PillGeometry(fromIndex);
    var version = ++_pillVersion;

    ActivePill.CancelAnimations();
    ActivePill.TranslationX = startX - targetX;
    AbsoluteLayout.SetLayoutBounds(ActivePill, new Rect(targetX, y, width, height));
    _pillIndex = fromIndex;

    CozyMotion.Fire(async () =>
    {
      await ActivePill.TranslateToAsync(0, 0, CozyMotion.Base, CozyMotion.Enter);

      if (version != _pillVersion)
      {
        return;
      }

      ActivePill.TranslationX = 0;
      _pillIndex = _activeIndex;
    });
  }

  private (double X, double Y, double Width, double Height) PillGeometry(int index)
  {
    var itemWidth = Items.Width / Routes.Length;
    var width = Math.Clamp(itemWidth - PillInset, 32, 78);
    var x = (index * itemWidth) + ((itemWidth - width) / 2);
    var y = (Items.Height - PillHeight) / 2;
    return (x, y, width, PillHeight);
  }

  private void ApplySelectionVisuals(bool bounceActive)
  {
    for (var index = 0; index < Routes.Length; index++)
    {
      var isActive = index == _activeIndex;
      var colorKey = isActive ? "CozyAccent" : "CozySub";

      _icons[index].SetDynamicResource(Label.TextColorProperty, colorKey);
      _labels[index].SetDynamicResource(Label.TextColorProperty, colorKey);

      if (!isActive)
      {
        _icons[index].CancelAnimations();
        _icons[index].Scale = 1;
      }
    }

    if (bounceActive)
    {
      CozyMotion.Fire(() => CozyMotion.ScaleBounceAsync(_icons[_activeIndex], IconPeakScale));
    }
  }

  private async void OnItemTapped(object? sender, TappedEventArgs e)
  {
    if (e.Parameter is not string route)
    {
      return;
    }

    var index = Array.IndexOf(Routes, route);

    if (index < 0)
    {
      return;
    }

    if (sender is TapGestureRecognizer { Parent: VisualElement item })
    {
      _ = AnimatePressAsync(item);
    }

    if (index == _activeIndex || _navigating || Shell.Current is not { } shell)
    {
      return;
    }

    _navigating = true;

    try
    {
      if (BookingShortcut && route == "marketplace")
        await shell.Navigation.PushAsync(new Features.Bookings.BookingsPage());
      else await shell.GoToAsync($"//{route}");
    }
    catch (Exception)
    {
      // Navigation failures are surfaced by the destination page; the bar must never stay locked.
    }
    finally
    {
      _navigating = false;
    }
  }

  /// <summary>The 0.94 press feedback (≈80 ms down) before the page switches.</summary>
  private static async Task AnimatePressAsync(VisualElement item)
  {
    try
    {
      item.CancelAnimations();
      await item.ScaleToAsync(PressedScale, CozyMotion.Fast / 2, CozyMotion.Soft);
      item.Scale = 1;
    }
    catch (Exception)
    {
      // A page torn down mid-press is not a user-visible failure.
    }
  }
}
