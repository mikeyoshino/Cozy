namespace Cozy.User.App.Features.Feed;

using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Feed;
using Cozy.Mobile.Shared;
using Cozy.Contracts.Features.Feed.V2;
using Cozy.User.App.Features.Startup;
using static FeedCard;
using static FeedViewModel;

public partial class FeedPage : ContentPage
{
  private readonly FeedViewModel model = ServiceHelper.Get<FeedViewModel>();
  private ICozyApi Api => model.Api;
  private StartupSplash? splash;
  private string? token;
  private CancellationTokenSource account = new();
  private CancellationTokenSource? visible;
  private CancellationToken Ct => account.Token;
  private FeedDraftStore store = null!;
  private FeedDraft draft = new();
  private List<LocalPhoto> photos = [];
  private List<PendingPost> pending = [];
  private HashSet<(Guid, string)> inFlight = [];
  private Grid? overlay;
  private VerticalStackLayout sheet = null!;
  private PublicProfile? me;

  public FeedPage()
  {
    InitializeComponent();
    BindingContext = model;
    FeedList.Scrolled += (_, e) => { lastVisible = Math.Max(0, e.LastVisibleItemIndex); PrefetchAhead(); };
    model.PageLoaded += (_, _) => PrefetchAhead();
    foreach (var b in new[] { ComposeButton, Wordmark, ActivityButton })
    {
      b.TextColor = Colors.White; b.BackgroundColor = Colors.Transparent; b.Padding = 0;
    }
    SemanticProperties.SetDescription(ComposeButton, T("CreatePost"));
    SemanticProperties.SetDescription(Wordmark, T("Search"));
    SemanticProperties.SetDescription(ActivityButton, T("Notifications"));
    foreach (var b in new[] { ComposeButton, ActivityButton })
    {
      b.WidthRequest = 39; b.HeightRequest = 40; b.CornerRadius = 20; b.BorderWidth = 1;
      b.BorderColor = Color.FromArgb("#13FFFFFF"); b.BackgroundColor = Color.FromArgb("#78151518");
      b.FontFamily = "MaterialIcons"; b.Text = b == ComposeButton ? "\uE145" : "\uE87E";
    }
    var nav = new[] { "Home", "Radar", "Social", "Tickets", "You" };
    for (var i = 0; i < nav.Length; i++)
    {
      var key = nav[i];
      var items = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, InputTransparent = true };
      var glyph = new FeedIcon(key, Muted, 22);
      var caption = TextLabel(T(key), 9, Muted); caption.HorizontalTextAlignment = TextAlignment.Center;
      items.Add(glyph); items.Add(caption);
      var item = new Border { Content = items, StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 30 } };
      var tap = new TapGestureRecognizer(); tap.Tapped += async (_, _) => await Guard(() => Navigate(key));
      item.GestureRecognizers.Add(tap); SemanticProperties.SetDescription(item, T(key)); NavigationBar.Add(item, i);
    }
    SelectRoute();
    splash = new StartupSplash(); PageLayout.Add(splash);
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    visible?.Cancel(); visible = new();
    var ct = visible.Token;
    await Guard(async () =>
    {
      var load = StartAsync(ct);
      if (splash is { } intro)
      {
        splash = null;
        try { await intro.ShowUntilReadyAsync(load); }
        finally { PageLayout.Remove(intro); intro.Handler?.DisconnectHandler(); }
        (Shell.Current as AppShell)?.PrepareRadarDocument(this);
      }
      await load;
      if (!ct.IsCancellationRequested)
      {
        await Bookings.CheckoutRecovery.RestoreAsync(this);
        _ = PollAsync(ct);
      }
    });
  }

  private async Task StartAsync(CancellationToken visibility)
  {
    var current = await ServiceHelper.Get<IAuthStore>().GetTokenAsync();
    visibility.ThrowIfCancellationRequested();
    if (store is not null && current == token) { PrefetchAhead(); return; }
    account.Cancel(); account.Dispose(); account = new();
    var ct = Ct;
    token = current; me = null; Close();
    model.ResetAccount(); inFlight = []; draft = new(); photos = []; pending = [];
    lastVisible = 0; ActivityDot.IsVisible = false; FeedHeader.Clear(); SelectRoute();
    var journal = store = new FeedDraftStore(FileSystem.AppDataDirectory, current);
    var restoredDraft = await journal.LoadAsync<FeedDraft>("draft", ct);
    var restoredPhotos = await journal.LoadAsync<List<LocalPhoto>>("photos", ct);
    var restoredPending = await journal.LoadAsync<List<PendingPost>>("pending", ct);
    ct.ThrowIfCancellationRequested();
    draft = restoredDraft ?? new(); photos = restoredPhotos ?? []; pending = restoredPending ?? [];
    foreach (var photo in photos.Where(p => draft.Photos.All(x => x.Id != p.Id)))
    {
      draft.Photos.Add(new(photo.Id, photo.MediaId, "Failed"));
    }

    RenderPending();
    await model.RefreshAsync();
  }

  private int lastVisible;
  private string? prefetchKey;
  private CancellationToken prefetchedGeneration;
  private CancellationTokenSource? prefetch;

  private void PrefetchAhead()
  {
    if (visible is null || visible.IsCancellationRequested)
    {
      return;
    }

    var paths = model.Posts.Skip(lastVisible + 1).Take(2).Select(post =>
      FeedCard.PrimaryVariant(post.Media.FirstOrDefault())?.Url ?? post.Author.AvatarUrl)
      .OfType<string>().ToArray();
    var generation = model.RequestLifetime;
    var key = string.Join("|", paths);
    if (prefetchedGeneration == generation && prefetchKey == key)
    {
      return;
    }

    prefetchKey = key; prefetchedGeneration = generation;
    prefetch?.Cancel(); prefetch?.Dispose();
    prefetch = CancellationTokenSource.CreateLinkedTokenSource(generation, Ct, visible.Token);
    _ = WarmAsync(paths, prefetch.Token);
  }

  private async Task WarmAsync(string[] paths, CancellationToken ct)
  {
    try { await Task.WhenAll(paths.Select(p => Api.PrefetchFeedImageAsync(p, ct))); }
    catch (Exception e) when (e is OperationCanceledException or HttpRequestException or IOException) { }
  }

  protected override void OnDisappearing() { visible?.Cancel(); prefetchKey = null; base.OnDisappearing(); }
  protected override bool OnBackButtonPressed()
  {
    if (overlay is not null) { if (composerGate.CurrentCount != 0) { Close(); } return true; }
    if (model.Saved) { _ = Guard(() => Navigate("Home")); return true; }
    return base.OnBackButtonPressed();
  }

  private void SelectRoute()
  {
    for (var i = 0; i < NavigationBar.Children.Count; i++)
    {
      var active = i == 0;
      var item = (Border)NavigationBar.Children[i];
      item.BackgroundColor = active ? Color.FromArgb("#3b292f") : Colors.Transparent;
      var items = (VerticalStackLayout)item.Content!;
      var tint = Color.FromArgb(active ? "#ff6875" : "#87858e");
      ((FeedIcon)items.Children[0]).Tint = tint;
      ((Label)items.Children[1]).TextColor = tint;
    }
  }

  private async Task Navigate(string key)
  {
    Close();
    switch (key)
    {
      case "Home":
      case "Saved":
        model.Saved = key == "Saved"; RenderPending();
        SelectRoute();
        await model.RefreshAsync(); break;
      case "Radar": await Shell.Current.GoToAsync("//radar"); break;
      case "Social": await Shell.Current.GoToAsync("//community"); break;
      case "Tickets": await Navigation.PushAsync(new Bookings.BookingsPage()); break;
      case "You":
        if (string.IsNullOrWhiteSpace(await ServiceHelper.Get<IAuthStore>().GetTokenAsync())) { await Shell.Current.GoToAsync("//profile"); break; }
        me = Value(await Api.GetOwnFeedProfileAsync(Ct)); await Profile(me.Id); break;
    }
  }

  internal Task Venue(VenueSummary v) => Navigation.PushAsync(new Bookings.VenueNightPage(v.Id, v.Name, Guid.NewGuid()));

  internal async Task Guard(Func<Task> action)
  {
    try { await action(); }
    catch (OperationCanceledException) when (Ct.IsCancellationRequested || visible?.IsCancellationRequested == true) { }
    catch (Exception e)
    {
      var key = e is HttpRequestException or OperationCanceledException ? "NetworkError" : e.Message;
      await DisplayAlertAsync(T("Unavailable"), T(key), T("Close"));
      if (key == "LoginRequired")
      {
        Close();
        await Shell.Current.GoToAsync("//profile");
      }
    }
  }

  private static TResult Value<TResult>(ApiResult<TResult> response) => response.Success ? response.Data! :
    throw new InvalidOperationException(response.HttpStatus == 401 ? "LoginRequired" : response.UserMessage ?? "NetworkError");

  private void Close() { if (overlay is not null) { PageLayout.Remove(overlay); } overlay = null; }
  private VerticalStackLayout sheetFooter = null!;

  private void Open(string title)
  {
    Close();
    var thread = title is "Comments" or "ViewReplies";
    var background = Color.FromArgb(thread ? "#1b1b1f" : "#202024");
    overlay = new Grid { BackgroundColor = Color.FromArgb("#99000000") };
    var dismiss = new BoxView { Color = Colors.Transparent };
    var tap = new TapGestureRecognizer();
    tap.Tapped += (_, _) => Close();
    dismiss.GestureRecognizers.Add(tap);
    overlay.Add(dismiss);

    var panel = new Grid
    {
      Padding = thread ? new Thickness(17, 15, 17, 16) : new Thickness(22, 16, 22, 22),
      RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(thread ? GridLength.Star : GridLength.Auto), new(GridLength.Auto) }
    };
    var grip = new Border
    {
      HeightRequest = 4,
      WidthRequest = thread ? 38 : 32,
      StrokeThickness = 0,
      BackgroundColor = Color.FromArgb("#77747b"),
      StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 2 },
      HorizontalOptions = LayoutOptions.Center,
      Margin = new Thickness(0, 0, 0, 12)
    };
    panel.Add(grip);
    var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
    var heading = TextLabel(T(title), thread ? 18 : 22);
    heading.FontAttributes = FontAttributes.Bold;
    heading.HorizontalOptions = thread ? LayoutOptions.Center : LayoutOptions.Start;
    heading.Margin = thread ? 0 : new Thickness(0, 0, 40, 0);
    header.Add(heading);
    var close = Action("\uE5CD", () => { Close(); return Task.CompletedTask; }, T("Close"));
    close.FontFamily = "MaterialIcons"; close.FontSize = 17; close.MinimumWidthRequest = close.MinimumHeightRequest = 0;
    close.WidthRequest = close.HeightRequest = 34; close.CornerRadius = 17; close.Padding = 0;
    close.BackgroundColor = Color.FromArgb("#29292e"); close.HorizontalOptions = LayoutOptions.End;
    header.Add(close); panel.Add(header, 0, 1);

    sheet = new VerticalStackLayout { Spacing = thread ? 0 : 9 };
    var scroll = new ScrollView { Content = sheet };
    panel.Add(scroll, 0, 2);
    sheetFooter = new VerticalStackLayout { Spacing = 6 };
    panel.Add(sheetFooter, 0, 3);
    var border = new Border
    {
      VerticalOptions = LayoutOptions.End,
      StrokeThickness = 1,
      Stroke = Color.FromArgb("#3b393e"),
      BackgroundColor = background,
      StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(26, 26, 0, 0) },
      Content = panel
    };
    var layer = overlay;
    void Fit(double height)
    {
      if (height <= 0) { return; }
      if (thread) { border.HeightRequest = height * 0.90; }
      else { scroll.MaximumHeightRequest = Math.Max(32, height * 0.92 - 105); }
    }
    Fit(PageLayout.Height);
    layer.SizeChanged += (_, _) => Fit(layer.Height);
    layer.Add(border); PageLayout.Add(layer);
  }

  private static void StyleEditor(Editor editor)
  {
    editor.BackgroundColor = Colors.Transparent;
    editor.PlaceholderColor = Color.FromArgb("#8c8390");
#if ANDROID
    editor.HandlerChanged += (_, _) =>
    {
      if (editor.Handler?.PlatformView is Android.Widget.EditText native)
      {
        native.Background = null;
        native.SetPadding(0, 0, 0, 0);
      }
    };
#endif
  }

  private static Button ToolButton(Button button, string glyph, Color? color = null)
  {
    button.TextColor = color ?? Color.FromArgb("#c5b7c8");
    button.FontSize = 11; button.Padding = new Thickness(2, 3); button.MinimumWidthRequest = 0;
    button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 4);
    button.ImageSource = new FontImageSource { Glyph = glyph, FontFamily = "MaterialIcons", Size = 17, Color = button.TextColor };
    return button;
  }

  private static Border SheetAvatar(string name, string? image)
  {
    var initials = TextLabel(string.Concat(name.Take(2)), 12);
    initials.HorizontalTextAlignment = TextAlignment.Center;
    return new Border
    {
      HeightRequest = 34,
      WidthRequest = 34,
      StrokeThickness = 0,
      BackgroundColor = Color.FromArgb("#573747"),
      StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 17 },
      Content = Photo(image) is { } source ? new Image { Source = source, Aspect = Aspect.AspectFill } : initials
    };
  }

  private Button Command(string key, Func<Task> command) => Action(T(key), () => Guard(command));

  internal Task ShowGallery(PostDetails post, int position)
  {
    Open("Photo"); var gallery = Gallery(post, true); sheet.Add(gallery); gallery.Position = position; return Task.CompletedTask;
  }

  private async void Compose(object? sender, EventArgs e) => await Guard(Composer);
  private async void Notifications(object? sender, EventArgs e) => await Guard(ShowNotifications);
  private void Search(object? sender, EventArgs e)
  {
    Open("SearchPosts");
    var q = new Entry { Text = model.Query, Placeholder = T("SearchPosts"), TextColor = Colors.White }; sheet.Add(q);
    var mode = model.Mode;
    var nearby = model.Nearby;
    var buttons = new List<(string Mode, Button Button)>();
    var modes = new HorizontalStackLayout();
    foreach (var (key, value) in new[] { ("All", "all"), ("Following", "following"), ("Nearby", "nearby") })
    {
      var button = Command(key, async () =>
      {
        if (value == "nearby")
        {
          nearby = (await ServiceHelper.Get<ILocationProvider>().GetCurrentAsync(Ct)).Point;
          if (nearby is null)
          {
            throw new InvalidOperationException("LocationDenied");
          }
        }
        mode = value;
        foreach (var item in buttons)
        {
          item.Button.TextColor = item.Mode == mode ? Accent : Colors.White;
        }
      });
      button.TextColor = value == mode ? Accent : Colors.White;
      buttons.Add((value, button)); modes.Add(button);
    }
    sheet.Add(modes);
    async Task Apply()
    {
      model.Mode = mode; model.Nearby = mode == "nearby" ? nearby : null;
      model.Query = q.Text?.Trim() ?? ""; Close(); await model.RefreshAsync();
    }
    sheet.Add(Command("Search", Apply));
    sheet.Add(Command("SavedPosts", () => Navigate("Saved")));
    q.Completed += async (_, _) => await Guard(Apply);
  }

  internal async Task Like(PostDetails post)
  {
    var active = inFlight;
    if (!active.Add((post.Id, "like")))
    {
      return;
    }

    var ct = Ct;
    var next = post with { Liked = !post.Liked, LikeCount = post.LikeCount + (post.Liked ? -1 : 1) };
    model.Replace(next);
    try
    {
      var result = Value(await Api.SetFeedLikeAsync(post.Id, next.Liked, ct)); ct.ThrowIfCancellationRequested();
      model.Replace((model.Posts.FirstOrDefault(p => p.Id == post.Id) ?? next) with { Liked = result.Liked, LikeCount = result.LikeCount });
    }
    catch { if (!ct.IsCancellationRequested) { model.Replace((model.Posts.FirstOrDefault(p => p.Id == post.Id) ?? post) with { Liked = post.Liked, LikeCount = post.LikeCount }); } throw; }
    finally { active.Remove((post.Id, "like")); }
  }
  internal async Task Save(PostDetails post)
  {
    var active = inFlight;
    if (!active.Add((post.Id, "save")))
    {
      return;
    }

    var ct = Ct;
    model.Replace(post with { Saved = !post.Saved });
    try
    {
      Value(await Api.SetFeedSaveAsync(post.Id, !post.Saved, ct)); ct.ThrowIfCancellationRequested(); if (model.Saved && post.Saved)
      {
        Remove(post.Id);
      }
    }
    catch { if (!ct.IsCancellationRequested) { model.Replace((model.Posts.FirstOrDefault(p => p.Id == post.Id) ?? post) with { Saved = post.Saved }); } throw; }
    finally { active.Remove((post.Id, "save")); }
  }

  private void Remove(Guid id)
  {
    var row = model.Posts.FirstOrDefault(x => x.Id == id); if (row is not null)
    {
      model.Posts.Remove(row);
    }
  }

  internal Task Options(PostDetails post)
  {
    Open("PostOptions");
    foreach (var option in post.AllowedActions)
    {
      var key = option.ToLowerInvariant();
      sheet.Add(Command(key == "save" ? post.Saved ? "Unsave" : "Save" : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(key), async () =>
      {
        switch (key)
        {
          case "save": await Save(post); break;
          case "hide": Value(await Api.HideFeedPostAsync(post.Id, Ct)); Remove(post.Id); break;
          case "mute": Value(await Api.MuteFeedProfileAsync(post.Author.Id, Ct)); foreach (var p in model.Posts.Where(x => x.Author.Id == post.Author.Id).ToArray()) { Remove(p.Id); } break;
          case "report": Report(post); return;
          case "delete":
            if (!await DisplayAlertAsync(T("Delete"), T("DeleteConfirm"), T("Delete"), T("Cancel")))
            {
              return;
            }

            Value(await Api.DeleteFeedPostAsync(post.Id, post.Version, Ct)); Remove(post.Id); break;
        }
        Close();
      }));
    }
    return Task.CompletedTask;
  }
  private void Report(PostDetails post)
  {
    Open("Report");
    foreach (var reason in new[] { "harassment", "hate", "spam", "privacy", "other" })
    {
      var key = Guid.NewGuid().ToString();
      sheet.Add(Command("Reason_" + reason, async () => { Value(await Api.ReportFeedPostAsync(post.Id, new(reason), key, Ct)); Close(); await DisplayAlertAsync(T("Report"), T("ReportSent"), T("Close")); }));
    }
  }
}
