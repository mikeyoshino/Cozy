namespace Cozy.User.App.Features.Community;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.Safety;
using Cozy.Contracts.Features.Profiles;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Shared;
using Cozy.Mobile.Core.Social;
using Microsoft.Maui.Controls.Shapes;

public sealed class FriendProfileSheet : SocialPage
{
  private readonly Guid _user;
  private readonly Func<ConversationDto, Task> _open;
  private readonly VerticalStackLayout _body = new() { Spacing = 14, Padding = 20 };
  private readonly Button _retry;
  public FriendProfileSheet(PublicProfileDto profile, Func<ConversationDto, Task> open)
  {
    _user = profile.UserId; _open = open;
    BackgroundColor = Color.FromArgb("#B0000000");
    var close = SocialUi.Button(SocialText.Get("social.close"), async () => await Navigation.PopModalAsync());
    _retry = SocialUi.Button(SocialText.Get("social.retry"), Reload, canExecute: () => Live);
    _retry.IsVisible = false;
    Render(profile);
    _body.IsVisible = false;
    var frame = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(0, 14), Children =
      { new BoxView { Color = SocialUi.Muted, WidthRequest = 40, HeightRequest = 4, HorizontalOptions = LayoutOptions.Center },
        close, Status, _retry, new ScrollView { Content = _body, MaximumHeightRequest = 520 } } };
    Content = new Grid { Padding = new Thickness(12, 90, 12, 20), Children =
      { new Border { Content = frame, BackgroundColor = SocialUi.Surface,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(26) }, StrokeThickness = 0, VerticalOptions = LayoutOptions.End, MaximumHeightRequest = 720 } } };
  }
  private void Render(PublicProfileDto profile)
  {
    _body.Children.Clear();
    if (profile.AvatarMediaId is { } avatar)
    {
      var image = new Image { Source = Api.PublicPhotoUri(avatar), Aspect = Aspect.AspectFill, WidthRequest = 80, HeightRequest = 80, HorizontalOptions = LayoutOptions.Start };
      SemanticProperties.SetDescription(image, SocialText.Get("social.avatar"));
      _body.Children.Add(image);
    }
    _body.Children.Add(SocialUi.Text(profile.DisplayName, 24, true));
    if (profile.SelfDeclaredAge is { } age) _body.Children.Add(SocialUi.Text(SocialText.Format("social.age", age), 14));
    _body.Children.Add(SocialUi.Text(profile.Bio.Length == 0 ? SocialText.Get("social.music_together") : profile.Bio));
    _body.Children.Add(SocialUi.Text(SocialText.Get("social.music_common"), 11, true));
    _body.Children.Add(SocialUi.Text(string.Join(" · ", profile.SharedGenres.Select(x => x.Name))));
    if (profile.FavoriteArtists is { Length: > 0 } artists)
    {
      _body.Children.Add(SocialUi.Text(SocialText.Get("social.favorite_artists"), 11, true));
      _body.Children.Add(SocialUi.Text(string.Join(" · ", artists)));
    }
    var grid = new Grid { ColumnDefinitions = new() { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 4, RowSpacing = 4 };
    var count = Math.Min(9, profile.PublicPhotoIds.Length);
    for (var row = 0; row < (count + 2) / 3; row++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
    for (var i = 0; i < count; i++)
    {
      var image = new Image { Source = Api.PublicPhotoUri(profile.PublicPhotoIds[i]), Aspect = Aspect.AspectFill, HeightRequest = 100 };
      SemanticProperties.SetDescription(image, SocialText.Format("social.public_photo_number", i + 1));
      grid.Add(image, i % 3, i / 3);
    }
    _body.Children.Add(grid);
    _body.Children.Add(SocialUi.Button(SocialText.Get("social.say_hello"), () => Run(async () =>
    {
      var room = Data(await Api.StartDirectAsync(_user, Ct));
      if (room is null) return;
      await Navigation.PopModalAsync();
      await _open(room);
    }), true));
    _body.Children.Add(SocialUi.Text(SocialText.Get("social.profile_rules"), 12));
    _body.Children.Add(SocialUi.Button(SocialText.Get("social.block"), () => Run(async () =>
    {
      if (Data(await Api.BlockAsync(_user, Ct)) is not null) await Navigation.PopModalAsync();
    })));
    _body.Children.Add(SocialUi.Button(SocialText.Get("social.report"), () => Run(async () =>
    {
      var reason = await SocialUi.ReportReason(this, SocialText.Get("social.report_profile"));
      if (reason is null) return;
      if (Data(await Api.ReportAsync(new ReportUserCommand(_user, null, null, reason, ""), Ct)) is not null) Status.Text = SocialText.Get("social.report_saved");
    })));
  }
  protected override async void OnAppearing()
  {
    base.OnAppearing();
    await Reload();
  }
  private async Task Reload()
  {
    _body.IsVisible = false;
    _retry.IsVisible = false;
    await Run(async () =>
    {
      var profile = await ServiceHelper.Get<IProfilesApi>().GetPublicProfileAsync(_user, Ct);
      var current = Data(profile);
      if (current is null || current.UserId != _user) return;
      Render(current);
      _body.IsVisible = true;
      Status.Text = "";
    });
    if (Live) _retry.IsVisible = !_body.IsVisible;
  }
  protected override void ClearPrivateState() { _body.Children.Clear(); _body.IsVisible = false; _retry.IsVisible = false; }
}
