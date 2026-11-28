namespace Cozy.User.App.Features.Community;

using System.Collections.ObjectModel;
using Cozy.Contracts.Features.Chat;
using Cozy.Mobile.Core.Social;

public sealed class ReceiptSheet : SocialPage
{
  private readonly Guid _room;
  private readonly long _sequence;
  private string? _cursor;
  private readonly ObservableCollection<ReceiptMemberDto> _members = [];
  private readonly Label _count = SocialUi.Text("", 20, true);
  public ReceiptSheet(Guid room, long sequence)
  {
    _room = room; _sequence = sequence;
    var root = new Grid { Padding = 22, RowDefinitions = new() { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
    root.Add(new VerticalStackLayout { Spacing = 12, Children = { SocialUi.Button(SocialText.Get("social.close"), async () => await Navigation.PopModalAsync()),
      SocialUi.Text(SocialText.Get("social.receipts"), 24, true), _count, Status } });
    var list = new CollectionView { ItemsSource = _members, ItemTemplate = new DataTemplate(() =>
    {
      var label = SocialUi.Text("", 13);
      label.BindingContextChanged += (_, _) =>
      {
        if (label.BindingContext is ReceiptMemberDto member) label.Text = $"{member.DisplayName} · {SocialText.Get(member.ReadSequence >= _sequence ? "social.read" : "social.not_read")}";
      };
      return label;
    }) };
    root.Add(list, 0, 1); root.Add(SocialUi.Button(SocialText.Get("social.more_readers"), () => Run(() => Load(false))), 0, 2); Content = root;
  }
  protected override async void OnAppearing() { base.OnAppearing(); await Run(() => Load(true)); }
  private async Task Load(bool reset)
  {
    if (!reset && _cursor is null) return;
    var page = Data(await Api.ReceiptsAsync(_room, _sequence, reset ? null : _cursor, Ct));
    if (page is null) return;
    if (reset) _members.Clear();
    _count.Text = SocialText.Format("social.read_count", page.ReadCount, page.EligibleCount);
    foreach (var member in page.Items) if (!_members.Any(x => x.UserId == member.UserId)) _members.Add(member);
    _cursor = page.NextCursor;
  }
  protected override void ClearPrivateState() { _members.Clear(); _count.Text = ""; }
}
