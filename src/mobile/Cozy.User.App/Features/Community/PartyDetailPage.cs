namespace Cozy.User.App.Features.Community;

using System.Collections.ObjectModel;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Parties;
using Cozy.Mobile.Core.Social;

public sealed class PartyDetailPage : SocialPage
{
  private readonly Guid _id;
  private PartyDto? _party;
  private readonly Label _title = SocialUi.Text("", 26, true), _details = SocialUi.Text(""), _membership = SocialUi.Text("");
  private readonly VerticalStackLayout _actions = new() { Spacing = 10 };
  private readonly ObservableCollection<PartyMemberDto> _members = [];
  private readonly CollectionView _list;
  private string? _cursor;
  private bool _requests;

  public PartyDetailPage(Guid id)
  {
    _id = id;
    var root = new Grid { RowDefinitions = new() { new(GridLength.Auto), new(GridLength.Star) }, Padding = 20, RowSpacing = 12 };
    var header = new VerticalStackLayout { Spacing = 12, Children =
      { SocialUi.Button(SocialText.Get("social.back"), async () => await Navigation.PopAsync()), _title, _details, _membership, Status, _actions } };
    root.Add(header);
    _list = new CollectionView { ItemsSource = _members, SelectionMode = SelectionMode.Single, RemainingItemsThreshold = 3 };
    _list.ItemTemplate = new DataTemplate(() =>
    {
      var name = SocialUi.Text("", 15, true);
      var state = SocialUi.Text("", 12);
      name.SetBinding(Label.TextProperty, nameof(PartyMemberDto.DisplayName));
      state.BindingContextChanged += (_, _) => { if (state.BindingContext is PartyMemberDto member) state.Text = SocialText.State(member.State); };
      return SocialUi.Card(new VerticalStackLayout { Spacing = 6, Children = { name, state } });
    });
    _list.SelectionChanged += Selected;
    _list.RemainingItemsThresholdReached += async (_, _) => { if (_cursor is not null) await Run(() => LoadMembers(false)); };
    root.Add(_list, 0, 1); Content = root;
  }
  protected override async void OnAppearing() { base.OnAppearing(); await Run(Refresh); }
  private async Task Refresh()
  {
    var party = Data(await Api.PartyAsync(_id, Ct));
    if (party is null) return;
    _party = party;
    _title.Text = party.Name;
    _details.Text = $"{party.Location}\n{party.StartsAt.ToLocalTime():dd MMM yyyy HH:mm} – {party.EndsAt.ToLocalTime():HH:mm}\n" +
      (party.MaximumAge is { } max ? SocialText.Format("social.age_range_people", party.MinimumAge, max, party.ApprovedCount, party.Capacity)
        : SocialText.Format("social.age_people", party.MinimumAge, party.ApprovedCount, party.Capacity));
    _membership.Text = party.State != "Open" ? SocialText.State(party.State) : party.OwnMembershipState is { } member ? SocialText.State(member)
      : party.ApprovedCount >= party.Capacity ? SocialText.State("Full") : SocialText.Get("social.host_approval");
    _actions.Children.Clear(); _members.Clear(); _cursor = null;
    if (party.OwnMembershipState == "Approved")
    {
      _actions.Children.Add(SocialUi.Button(SocialText.Get("social.open_party_chat"), async () => await Navigation.PushAsync(new ConversationPage(
        new ConversationDto(party.ConversationId, "Party", "Accepted", party.Name, 0, 0, party.Version), party.Id)), true));
      _requests = party.HostId == Session.AccountId && party.State == "Open";
      if (party.HostId == Session.AccountId && party.State == "Open")
      {
        _actions.Children.Add(SocialUi.Button(SocialText.Get("social.end_party"), () => Change("end")));
        _actions.Children.Add(SocialUi.Button(SocialText.Get("social.cancel_party"), () => Change("cancel")));
        _actions.Children.Add(SocialUi.Text(SocialText.Get("social.requests"), 12, true));
      }
      else _actions.Children.Add(SocialUi.Button(SocialText.Get("social.leave_party"), () => Change("leave")));
      await LoadMembers(true);
    }
    else if (party.OwnMembershipState == "Pending" && party.State == "Open")
      _actions.Children.Add(SocialUi.Button(SocialText.Get("social.withdraw"), () => Change("withdraw")));
    else if (party.State == "Open" && party.ApprovedCount < party.Capacity)
      _actions.Children.Add(SocialUi.Button(SocialText.Get("social.request"), () => Change("request"), true));
    Status.Text = SocialText.Get("social.host_seats");
  }
  private Task Change(string action, Guid? target = null) => Run(async () =>
  {
    if (Data(await Api.ChangePartyAsync(_id, action, target, Ct)) is not null) await Refresh();
  });
  private async Task LoadMembers(bool reset)
  {
    var page = Data(await Api.PartyMembersAsync(_id, _requests, reset ? null : _cursor, Ct));
    if (page is null) return;
    if (reset) _members.Clear();
    foreach (var member in page.Items) if (!_members.Any(x => x.UserId == member.UserId)) _members.Add(member);
    _cursor = page.NextCursor;
  }
  private async void Selected(object? sender, SelectionChangedEventArgs e)
  {
    if (!_requests || e.CurrentSelection.FirstOrDefault() is not PartyMemberDto member) return;
    _list.SelectedItem = null;
    var result = await SocialUi.Pick(this, member.DisplayName, ["approve", "reject"], key => SocialText.Get("social." + key));
    if (result is not null) await Change(result, member.UserId);
  }
  protected override void ClearPrivateState() { _members.Clear(); _actions.Children.Clear(); _title.Text = _details.Text = _membership.Text = ""; }
}
