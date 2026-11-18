namespace Cozy.User.App.Features.Feed;

using System.Collections.ObjectModel;
using System.Globalization;
using Cozy.Contracts.Features.Feed.GetFeed;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Mvvm;

/// <summary>
/// The feed's data: the community posts plus the "tonight" hero event, which is the first radar result
/// around the Thonglor sample centre so the feed hero stays honest before any location permission.
/// </summary>
public sealed class FeedViewModel : BaseViewModel
{
  private readonly ICozyApi _api;

  private RadarEvent? _heroEvent;

  public FeedViewModel(ICozyApi api)
  {
    _api = api;
    RefreshCommand = new AsyncCommand(LoadAsync);
  }

  public ObservableCollection<FeedPostRow> Posts { get; } = [];

  /// <summary>The card under "คืนนี้ ไปไหนดี?" — the nearest upcoming radar event.</summary>
  public RadarEvent? HeroEvent
  {
    get => _heroEvent;
    private set
    {
      if (SetProperty(ref _heroEvent, value))
      {
        OnPropertyChanged(nameof(HasHero));
        OnPropertyChanged(nameof(HeroVenueLine));
      }
    }
  }

  public bool HasHero => HeroEvent is not null;

  public string HeroVenueLine => HeroEvent is { } featured
    ? string.Concat(
      featured.VenueName,
      string.IsNullOrWhiteSpace(featured.VenueArea) ? string.Empty : $" · {featured.VenueArea}",
      " · ",
      featured.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture))
    : string.Empty;

  public AsyncCommand RefreshCommand { get; }

  public override Task OnAppearingAsync() => Posts.Count == 0 ? LoadAsync() : Task.CompletedTask;

  private Task LoadAsync() => RunAsync(async () =>
  {
    await LoadFeedAsync();
    await LoadHeroAsync();
  });

  private async Task LoadFeedAsync()
  {
    var result = await _api.GetFeedAsync(new GetFeedQuery());

    if (!result.Success || result.Data is null)
    {
      Error = result.Message ?? "โหลดฟีดไม่สำเร็จ";
      return;
    }

    Posts.Clear();

    foreach (var post in result.Data.Posts)
    {
      Posts.Add(new FeedPostRow(post));
    }
  }

  private async Task LoadHeroAsync()
  {
    var query = new SearchRadarQuery(
      RadarDefaults.Thonglor.Latitude,
      RadarDefaults.Thonglor.Longitude,
      RadarDefaults.DefaultRadiusKm,
      GenreIds: null);

    var result = await _api.SearchRadarAsync(query);

    if (!result.Success || result.Data is null)
    {
      return;
    }

    HeroEvent = result.Data.Events.FirstOrDefault();
  }
}

/// <summary>
/// One feed post with the display strings the mock's card needs. The contract carries an author id
/// without a display name, so the card shows the community identity instead of inventing a person.
/// </summary>
public sealed class FeedPostRow
{
  private static readonly CultureInfo ThaiCulture = CultureInfo.GetCultureInfo("th-TH");

  public FeedPostRow(FeedPost post)
  {
    ArgumentNullException.ThrowIfNull(post);

    Text = post.Text;
    LikeText = post.LikeCount.ToString(CultureInfo.InvariantCulture);
    TimeText = FormatCreatedAt(post.CreatedAt);
    AuthorName = "Cozy";
    Initials = "Co";
  }

  public string AuthorName { get; }

  public string Initials { get; }

  public string TimeText { get; }

  public string Text { get; }

  public string LikeText { get; }

  /// <summary>
  /// Renders a post timestamp in the device's local time. The API sends UTC, so formatting the raw value
  /// showed the wrong hour; <see cref="DateTimeOffset.ToLocalTime"/> fixes it before formatting HH:mm.
  /// </summary>
  private static string FormatCreatedAt(DateTimeOffset createdAt)
  {
    var local = createdAt.ToLocalTime();
    var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);

    return local.Date == DateTimeOffset.Now.Date
      ? $"{time} น."
      : $"{local.ToString("d MMM", ThaiCulture)} · {time} น.";
  }
}
