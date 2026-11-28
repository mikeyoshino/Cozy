namespace Cozy.User.App.Features.Community;

using System.Collections.ObjectModel;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Shared;
using Cozy.Mobile.Core.Social;

public partial class CommunityPage : SocialPage
{
  private readonly ObservableCollection<SocialRow> _rows = [];
  private readonly IProfilesApi _profiles = ServiceHelper.Get<IProfilesApi>();
  private readonly Dictionary<string, string?> _chatCursors = [];
  private readonly LatestSelectionLoader _load = new();
  private string _tab = "chat", _partySection = "tonight";
  private string? _cursor;
  private bool _loaded;

  public CommunityPage()
  {
    InitializeComponent();
    Rows.ItemsSource = _rows;
    Rows.ItemTemplate = new DataTemplate(SocialUi.RowTemplate);
    Filters.Children.Add(Status);
    SemanticProperties.SetDescription(CreateButton, SocialText.Get("social.create_party"));
    SelectStyle();
  }
  protected override async void OnAppearing()
  {
    base.OnAppearing();
    Session.Changed += Changed;
    await Run(() => Load(true));
  }
  protected override void OnDisappearing()
  {
    Session.Changed -= Changed;
    _load.Cancel();
    base.OnDisappearing();
  }
  protected override void ClearPrivateState() { _load.Cancel(); _rows.Clear(); _cursor = null; _chatCursors.Clear(); _loaded = false; }
  private void Changed(SocialInvalidation? change)
  {
    if (_tab == "chat" && change?.Kind != "ReceiptsChanged") Dispatcher.Dispatch(async () => await Run(() => Load(true)));
  }
  private async void ChatClicked(object? sender, EventArgs e) => await Select("chat");
  private async void FriendsClicked(object? sender, EventArgs e) => await Select("friends");
  private async void PartyClicked(object? sender, EventArgs e) => await Select("party");
  private async Task Select(string tab)
  {
    _tab = tab; _loaded = false; _rows.Clear(); _cursor = null; _chatCursors.Clear(); SelectStyle();
    await Run(() => Load(true));
  }
  private void SelectStyle()
  {
    foreach (var (button, tab) in new[] { (ChatTab, "chat"), (FriendsTab, "friends"), (PartyTab, "party") })
    {
      button.BackgroundColor = _tab == tab ? SocialUi.Accent : SocialUi.Surface;
      button.TextColor = SocialUi.Ink; button.CornerRadius = 18; button.MinimumHeightRequest = 48;
    }
    CreateButton.IsVisible = _tab == "party";
    Filters.Children.Clear();
    if (_tab == "party")
    {
      var filter = new HorizontalStackLayout { Spacing = 8 };
      foreach (var section in new[] { "tonight", "upcoming", "mine" })
      {
        var value = section;
        filter.Children.Add(SocialUi.Button(SocialText.Get("social." + section), async () =>
        {
          _partySection = value; _cursor = null; _rows.Clear(); _loaded = false; SelectStyle(); await Run(() => Load(true));
        }, value == _partySection));
      }
      Filters.Children.Add(filter);
    }
    if (_tab == "friends") Filters.Children.Add(SocialUi.Text(SocialText.Get("social.shared_taste"), 12));
    Filters.Children.Add(Status);
  }
  private async Task Load(bool reset)
  {
    if (!Live) return;
    var tab = _tab;
    var partySection = _partySection;
    await _load.RunAsync(Ct, async ct =>
    {
      if (!Live || tab != _tab || partySection != _partySection) return;
      Status.Text = SocialText.Get("social.loading");
      var rows = new List<SocialRow>();
      var cursors = new Dictionary<string, string?>(_chatCursors);
      var cursor = _cursor;
      if (tab == "chat")
      {
        foreach (var section in new[] { "established", "incoming", "waiting" })
        {
          if (!reset && (!cursors.TryGetValue(section, out var next) || next is null)) continue;
          var response = await Api.ConversationsAsync(section, reset ? null : cursors.GetValueOrDefault(section), ct);
          ct.ThrowIfCancellationRequested();
          var page = Data(response);
          if (page is null) return;
          cursors[section] = page.NextCursor;
          var first = true;
          foreach (var room in page.Items)
          {
            rows.Add(new(room.Title, room.LastMessagePreview ?? (room.LastMessageHasAttachment ? SocialText.Get("social.photo") : ""),
              section == "waiting" ? SocialText.Get("social.wait_reply") : section == "incoming" ? SocialText.Get("social.reply_allow") : room.Kind == "Party" ? SocialText.Party : "",
              room.LastMessageAt?.ToLocalTime().ToString("HH:mm") ?? "", room.UnreadCount > 0 ? room.UnreadCount.ToString() : "", room,
              first ? SocialText.Get("social.section." + section) : ""));
            first = false;
          }
        }
      }
      else if (tab == "friends")
      {
        var response = await _profiles.DiscoverAsync(new DiscoverProfilesQuery(reset ? null : cursor, 30), ct);
        ct.ThrowIfCancellationRequested();
        var page = Data(response);
        if (page is null) return;
        cursor = page.NextCursor;
        rows.AddRange(page.Items.Select(p => new SocialRow($"{p.DisplayName}{(p.SelfDeclaredAge is { } age ? $", {age}" : "")}", p.Bio,
          string.Join(" · ", p.SharedGenres.Select(g => g.Name)), "", "", p, Avatar: p.AvatarMediaId is { } avatar ? Api.PublicPhotoUri(avatar) : null)));
      }
      else
      {
        var response = await Api.PartiesAsync(partySection, reset ? null : cursor, ct);
        ct.ThrowIfCancellationRequested();
        var page = Data(response);
        if (page is null) return;
        cursor = page.NextCursor;
        rows.AddRange(page.Items.Select(p => new SocialRow(p.Name, p.Location,
          p.MaximumAge is { } max ? SocialText.Format("social.age_range_people", p.MinimumAge, max, p.ApprovedCount, p.Capacity)
            : SocialText.Format("social.age_people", p.MinimumAge, p.ApprovedCount, p.Capacity),
          p.StartsAt.ToLocalTime().ToString("dd MMM HH:mm"), p.OwnMembershipState is { } membership ? SocialText.State(membership)
            : p.State != "Open" ? SocialText.State(p.State) : p.ApprovedCount >= p.Capacity ? SocialText.State("Full") : SocialText.Get("social.host_approval"), p)));
      }
      ct.ThrowIfCancellationRequested();
      if (!Live || tab != _tab || partySection != _partySection) return;
      _cursor = cursor;
      _chatCursors.Clear();
      foreach (var (section, next) in cursors) _chatCursors[section] = next;
      if (reset) _rows.Clear();
      foreach (var row in rows)
        if (!_rows.Any(x => Equals(x.Item, row.Item))) _rows.Add(row);
      _loaded = true;
      Status.Text = _rows.Count == 0 ? SocialText.Get(tab == "chat" ? "social.empty_chat" : tab == "friends" ? "social.empty_friends" : "social.empty_parties")
        : tab == "chat" ? Session.State : SocialText.Get(tab == "party" ? "social.host_counts" : "social.age_privacy");
    });
  }
  private async void MoreRows(object? sender, EventArgs args)
  {
    if (_loaded && (_cursor is not null || _chatCursors.Values.Any(x => x is not null))) await Run(() => Load(false));
  }
  private async void RowSelected(object? sender, SelectionChangedEventArgs e)
  {
    if (e.CurrentSelection.FirstOrDefault() is not SocialRow row) return;
    Rows.SelectedItem = null;
    await Run(async () =>
    {
      if (row.Item is ConversationDto room) await Navigation.PushAsync(new ConversationPage(room));
      else if (row.Item is PublicProfileDto profile) await Navigation.PushModalAsync(new FriendProfileSheet(profile, async conversation => await Navigation.PushAsync(new ConversationPage(conversation))));
      else if (row.Item is PartyDto party) await Navigation.PushAsync(new PartyDetailPage(party.Id));
    });
  }
  private async void CreateClicked(object? sender, EventArgs args) => await Run(async () => await Navigation.PushAsync(new CreatePartyPage()));
}
