namespace Cozy.User.App.Features.Radar;

using Cozy.User.App.Features.Bookings;
using Microsoft.Maui.Controls.Shapes;

public partial class RadarPage
{
  private string? _panelKey;
  private static readonly Color Ink = Color.FromArgb("#efefef");
  private static readonly Color Muted = Color.FromArgb("#969696");

  private static Label Text(string? value, double size = 14, bool bold = false)
  {
    return new Label { Text = value, FontSize = size, TextColor = Ink, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None };
  }

  private static Button ActionButton(string text, Action action)
  {
    var button = new Button { Text = text, BackgroundColor = Color.FromArgb("#292929"), TextColor = Ink, CornerRadius = 18, Padding = new Thickness(14, 10) };
    button.Clicked += (_, _) => action();
    return button;
  }

  private void OnLocate(object? sender, EventArgs e)
  {
    CloseSheet();
    _viewModel.LocateCommand.Execute(null);
    FitSearchArea();
  }

  private void OnNearby(object? sender, EventArgs e) { ShowNearby(); }
  private void OnCloseSheet(object? sender, EventArgs e) { CloseSheet(); }

  private void CloseSheet()
  {
    Sheet.IsVisible = false;
    _listing = false;
    _panelKey = null;
    _ = TabBar.SetHiddenAsync(false);
    _ = _viewModel.SelectVenueAsync(null);
    QueueRender();
  }

  private void ShowNearby()
  {
    _listing = true;
    Sheet.IsVisible = true;
    NearbyButton.IsVisible = false;
    _ = TabBar.SetHiddenAsync(true);
    var key = "list:" + string.Join("|", _viewModel.NearbyVenues.Select(v => $"{v.VenueId}:{v.DistanceKm}:{v.FeaturedArtist}"));
    if (_panelKey == key) { return; }
    _panelKey = key;
    SheetBody.Clear();
    SheetBody.Add(Text(RadarText.Get("Nearby"), 22, true));
    SheetBody.Add(Text(RadarText.Get("VenueCount", _viewModel.NearbyVenues.Count), 12));
    foreach (var venue in _viewModel.NearbyVenues)
    {
      var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)), ColumnSpacing = 12, Padding = new Thickness(0, 10) };
      var pin = _pins.FirstOrDefault(p => p.VenueId == venue.VenueId);
      var portrait = new Border { WidthRequest = 52, HeightRequest = 52, StrokeShape = new RoundRectangle { CornerRadius = 16 }, BackgroundColor = Color.FromArgb("#303030"), Stroke = Colors.Transparent };
      portrait.Content = pin?.ImageUrl is { } image ? new Image { Source = image, Aspect = Aspect.AspectFill } : Text("♫", 26);
      row.Add(portrait);
      var info = new VerticalStackLayout { Spacing = 4 };
      info.Add(Text(venue.VenueName, 15, true));
      info.Add(Text(pin?.HasArtist == true ? pin.Subtitle : venue.AddressLine, 11));
      row.Add(info, 1);
      row.Add(Text(RadarText.Get("Distance", venue.DistanceKm), 11), 2);
      var tap = new TapGestureRecognizer();
      tap.Tapped += (_, _) => { _listing = false; PinSelected?.Invoke(this, venue.VenueId); };
      row.GestureRecognizers.Add(tap);
      SheetBody.Add(row);
    }
  }

  private void ShowVenue()
  {
    if (_viewModel.SelectedVenue is not { } venue) { return; }
    _listing = false;
    Sheet.IsVisible = true;
    NearbyButton.IsVisible = false;
    _ = TabBar.SetHiddenAsync(true);
    var key = $"{venue.VenueId}:{_viewModel.DetailCoverImageUrl}:{_viewModel.IsDetailLoading}:{_viewModel.DetailError}:" + string.Join("|", _viewModel.DetailSchedule);
    if (_panelKey == key) { return; }
    _panelKey = key;
    SheetBody.Clear();
    if (_viewModel.DetailCoverImageUrl is { } cover)
    {
      SheetBody.Add(new Border { HeightRequest = 135, StrokeShape = new RoundRectangle { CornerRadius = 16 }, Stroke = Colors.Transparent, Content = new Image { Source = cover, Aspect = Aspect.AspectFill } });
    }
    SheetBody.Add(Text(venue.VenueName, 24, true));
    SheetBody.Add(Text(string.Join(" · ", new[] { venue.AddressLine, RadarText.Get("Distance", venue.DistanceKm) }.Where(v => !string.IsNullOrWhiteSpace(v))), 12));
    if (_viewModel.DetailError is { } error) { SheetBody.Add(Text(error, 12)); }
    var gigs = _viewModel.DetailSchedule.Where(gig => gig.Status != "Cancelled" && gig.Artists.Count > 0).OrderBy(gig => gig.Date).ThenBy(gig => gig.StartsAt).ToArray();
    var day = gigs.FirstOrDefault()?.Date;
    foreach (var gig in gigs.Where(gig => gig.Date == day))
    {
      foreach (var artist in gig.Artists)
      {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)), ColumnSpacing = 10 };
        row.Add(new Image { Source = artist.ImageUrl, WidthRequest = 36, HeightRequest = 36, Aspect = Aspect.AspectFill });
        row.Add(Text(artist.Name, 13, true), 1);
        row.Add(Text($"{gig.StartsAt:HH:mm}–{gig.EndsAt:HH:mm}", 11), 2);
        SheetBody.Add(row);
      }
    }
    if (gigs.Length == 0) { SheetBody.Add(Text(NightUi.T(_viewModel.IsDetailLoading ? "PeekLoading" : "PeekQuiet"), 12)); }
    var explore = ActionButton(NightUi.T("PeekExplore", venue.VenueName), async () => await Navigation.PushAsync(new VenueNightPage(venue.VenueId, venue.VenueName, _viewModel.SessionId)));
    explore.BackgroundColor = Color.FromArgb("#ff3834");
    explore.AutomationId = "RadarExploreVenue";
    SheetBody.Add(explore);
  }

  private void OnFilters(object? sender, EventArgs e)
  {
    if (_focused.HasValue) { CloseSheet(); }
    FilterBody.Clear();
    FilterBody.Add(Text(RadarText.Get("Radius"), 22, true));
    var value = Text(RadarText.Get("Distance", _viewModel.RadiusKm), 30, true);
    value.TextColor = Color.FromArgb("#ff3834");
    FilterBody.Add(value);
    var radius = new RadiusSlider { Minimum = 1, Maximum = 30, Step = 0.5, Value = _viewModel.RadiusKm, AutomationId = "RadarRadius" };
    radius.ValueChanged += async (_, km) =>
    {
      value.Text = RadarText.Get("Distance", km);
      await _viewModel.SetRadiusAsync(km);
    };
    FilterBody.Add(radius);
    FilterBody.Add(Text(RadarText.Get("Genres"), 16, true));
    var genres = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
    var choices = new List<(Button Button, Guid? Genre)>();
    void Highlight()
    {
      foreach (var choice in choices)
      {
        var selected = choice.Genre == _viewModel.SelectedGenre?.Id;
        choice.Button.BackgroundColor = Color.FromArgb(selected ? "#3B1A1E" : "#292929");
        choice.Button.BorderColor = Color.FromArgb(selected ? "#FF3834" : "#383838");
        choice.Button.BorderWidth = 1;
      }
    }
    var all = ActionButton(RadarText.Get("All"), async () =>
    {
      var request = _viewModel.SelectGenreAsync(null);
      Highlight();
      await request;
    });
    all.Margin = new Thickness(3);
    choices.Add((all, null));
    genres.Add(all);
    foreach (var genre in _viewModel.Genres)
    {
      var item = ActionButton(genre.Name, async () =>
      {
        var request = _viewModel.SelectGenreAsync(genre);
        Highlight();
        await request;
      });
      item.Margin = new Thickness(3);
      choices.Add((item, genre.Id));
      genres.Add(item);
    }
    Highlight();
    FilterBody.Add(genres);
    FilterBody.Add(ActionButton(NightUi.T("Close"), () => FilterOverlay.IsVisible = false));
    FilterOverlay.IsVisible = true;
  }
}
