namespace Cozy.User.App.Features.Community;

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.Safety;
using Cozy.Mobile.Core.Social;
using Cozy.Mobile.Shared;

public sealed class ConversationPage : SocialPage
{
  private ConversationDto _room;
  private readonly Guid? _party;
  private readonly SendJournal _journal = ServiceHelper.Get<SendJournal>();
  private readonly SocialSender _sender = ServiceHelper.Get<SocialSender>();
  private readonly ObservableCollection<MessageRow> _messages = [];
  private readonly Dictionary<Guid, MessageRow> _saved = [];
  private readonly SessionImageCache _images;
  private readonly SortedDictionary<long, string> _pageBoundaries = [];
  private readonly ForegroundReadTracker _read = new();
  private readonly CollectionView _history;
  private readonly Editor _composer = new() { Placeholder = SocialText.Get("social.write"), AutoSize = EditorAutoSizeOption.TextChanges, MaximumHeightRequest = 140,
    TextColor = SocialUi.Ink, BackgroundColor = SocialUi.Surface };
  private readonly Button _new;
  private readonly Button _send, _pick;
  private readonly ConversationHistoryState _catchup = new();
  private readonly SemaphoreSlim _fetch = new(1, 1);
  private string? _older;
  private long _lastRead;
  private int _first;
  private bool _nearBottom = true, _ready, _readPending, _hasLatestGap;
  private bool _accessRevoked;
  private byte[]? _pickedImage;
  private string? _pickedType, _pickedName;
  private bool CanSend => Live && !_accessRevoked;
  internal CancellationToken ImageLifetime => Ct;
  internal bool CanDisplayImage => Live && !_accessRevoked;

  public ConversationPage(ConversationDto room, Guid? partyId = null)
  {
    _room = room; _party = partyId; _images = new(Session);
    var root = new Grid { RowDefinitions = new() { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) }, RowSpacing = 6 };
    var header = new Grid { ColumnDefinitions = new() { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Padding = new Thickness(12, 10), ColumnSpacing = 10 };
    var back = SocialUi.Button("‹", async () => await Navigation.PopAsync());
    SemanticProperties.SetDescription(back, SocialText.Get("social.back")); header.Add(back);
    header.Add(new VerticalStackLayout { Spacing = 2, Children = { SocialUi.Text(room.Title, 20, true),
      SocialUi.Text(SocialText.Get(room.Kind == "Party" ? "social.party_conversation" : room.State == "Waiting" ? "social.introduction" : "social.direct"), 11) } }, 1);
    var options = SocialUi.Button("···", Options);
    SemanticProperties.SetDescription(options, SocialText.Get("social.options")); header.Add(options, 2);
    root.Add(header); root.Add(Status, 0, 1);
    _history = new CollectionView { ItemsSource = _messages, SelectionMode = SelectionMode.Single,
      ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset };
    _history.ItemTemplate = new DataTemplate(() => new ChatBubble(this));
    _history.Scrolled += Scrolled;
    _history.SelectionChanged += MessageSelected;
    root.Add(_history, 0, 2);
    _new = SocialUi.Button(SocialText.Get("social.new_messages"), () => Run(TakeLatest));
    _new.IsVisible = false; root.Add(_new, 0, 3);
    var composer = new Grid { ColumnDefinitions = new() { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
      Padding = new Thickness(12, 6, 12, 18), ColumnSpacing = 8 };
    _pick = SocialUi.Button("+", PickImage, canExecute: () => CanSend);
    composer.Add(_pick);
    composer.Add(_composer, 1);
    _send = SocialUi.Button("↑", () => SendNew(null, null, null), canExecute: () => CanSend);
    _send.WidthRequest = _send.HeightRequest = 48; _send.BackgroundColor = SocialUi.Sky; _send.TextColor = SocialUi.SkyInk;
    composer.Add(_send, 2); root.Add(composer, 0, 4);
    SemanticProperties.SetDescription(_send, SocialText.Get("social.send"));
    SemanticProperties.SetDescription(_pick, SocialText.Get("social.add_image"));
    SemanticProperties.SetDescription(_composer, SocialText.Get("social.message_text"));
    Content = root;
  }
  protected override async void OnAppearing()
  {
    base.OnAppearing();
    if (_accessRevoked) { RevokeAccess(); return; }
    _composer.IsEnabled = _send.IsEnabled = _pick.IsEnabled = true;
    Session.Changed += Changed; Session.StateChanged += Foreground;
    _read.SetForeground(Session.Foreground);
    await Run(async () =>
    {
      await Fetch(_catchup.After == 0);
      if (!CanSend) return;
      await _journal.ReconcileAsync(Session.AccountId, _room.Id, _saved.Values.Select(x => x.Message!).ToArray(), Ct);
      foreach (var draft in (await _journal.LoadAsync(Session.AccountId, Ct)).Where(x => x.ConversationId == _room.Id))
        if (!_messages.Any(x => x.ClientId == draft.ClientMessageId)) _messages.Add(MessageRow.Draft(draft));
      if (_nearBottom && !_hasLatestGap) JumpToLatest();
      // Stable IDs are retried from the encrypted journal after process death or lost responses.
      foreach (var pending in _messages.Where(x => x.Pending is not null).ToArray()) await Retry(pending);
    });
  }
  protected override void OnDisappearing()
  {
    Session.Changed -= Changed; Session.StateChanged -= Foreground;
    _read.SetForeground(false); _ready = false;
    base.OnDisappearing();
  }
  private void Foreground() => _read.SetForeground(Live && Session.Foreground);
  private void Changed(SocialInvalidation? change)
  {
    if (change is not null && change.ConversationId != _room.Id) return;
    Dispatcher.Dispatch(async () =>
    {
      if (!Live) return;
      if (change?.Kind == "AccessRevoked") { RevokeAccess(); return; }
      if (change?.Kind == "ContentHidden") { ClearSavedWindow(); await Run(() => Fetch(true)); return; }
      if (change?.Kind == "ReceiptsChanged") await Run(RefreshVisibleReceipts);
      else await Run(() => Fetch(false));
    });
  }
  private async Task Fetch(bool bootstrap)
  {
    if (!Live) return;
    var ct = Ct;
    await _fetch.WaitAsync(ct);
    try
    {
      ct.ThrowIfCancellationRequested();
      if (bootstrap) ClearSavedWindow();
      var again = true;
      while (again && Live && !ct.IsCancellationRequested)
      {
        var result = await Api.MessagesAsync(_room.Id, null, bootstrap ? null : _catchup.After, ct);
        ct.ThrowIfCancellationRequested();
        if (result.HttpStatus is 403 or 404 && Live) { RevokeAccess(); return; }
        var page = Data(result);
        if (page is null) return;
        if (bootstrap) _older = page.OlderCursor;
        if (page.OlderCursor is not null && page.Items.Length > 0) _pageBoundaries[page.Items[0].Sequence] = page.OlderCursor;
        foreach (var message in page.Items) Merge(message);
        if (_room.Kind == "Direct" && _saved.Values.Select(x => x.Message!.SenderId).Distinct().Count() > 1)
          _room = _room with { State = "Accepted" };
        _catchup.Fetched(page.Items);
        again = !bootstrap && page.HasMoreAfter;
        bootstrap = false;
      }
      _ready = true;
      Status.Text = Session.State;
      if (_nearBottom && !_hasLatestGap) JumpToLatest(); else _new.IsVisible = true;
      Prune();
      if (!_nearBottom) PruneOlderWindow();
    }
    finally { _fetch.Release(); }
  }
  private void Merge(MessageDto message)
  {
    var pending = _messages.FirstOrDefault(x => x.Pending is not null && x.ClientId == message.ClientMessageId && x.IsOwn);
    if (pending is not null) { _messages.Remove(pending); }
    if (_saved.TryGetValue(message.Id, out var existing))
    {
      existing.Apply(message); return;
    }
    var row = MessageRow.Saved(message, message.SenderId == Session.AccountId, _room.Kind == "Party");
    _saved[message.Id] = row;
    var at = _messages.TakeWhile(x => x.Message is not null && x.Sequence < message.Sequence).Count();
    _messages.Insert(at, row);
  }
  private async Task Older()
  {
    if (_older is null || !Live || !await _fetch.WaitAsync(0, Ct)) return;
    try
    {
      var anchor = _messages.ElementAtOrDefault(_first);
      var page = Data(await Api.MessagesAsync(_room.Id, _older, null, Ct));
      if (page is null) return;
      foreach (var message in page.Items) Merge(message);
      _older = page.OlderCursor;
      PruneOlderWindow();
      if (anchor is not null) _history.ScrollTo(anchor, position: ScrollToPosition.Start, animate: false);
    }
    finally { _fetch.Release(); }
  }
  private async void Scrolled(object? sender, ItemsViewScrolledEventArgs e)
  {
    if (!Live || !_ready) return;
    _first = e.FirstVisibleItemIndex;
    _nearBottom = e.LastVisibleItemIndex >= _messages.Count - 2;
    for (var i = Math.Max(0, e.FirstVisibleItemIndex); i <= Math.Min(e.LastVisibleItemIndex, _messages.Count - 1); i++)
      _read.Display(_messages[i].Sequence, _messages[i].Message is not null);
    if (e.FirstVisibleItemIndex <= 2 && e.VerticalDelta < 0) await Run(Older);
    if (!_readPending && _read.VisibleSequence > _lastRead && Session.Foreground)
    {
      _readPending = true;
      await Run(async () =>
      {
        await Task.Delay(250, Ct);
        if (!Live || !Session.Foreground || _read.VisibleSequence <= _lastRead) return;
        var receipt = Data(await Api.ReadAsync(_room.Id, _read.VisibleSequence, Ct));
        if (receipt is not null) _lastRead = receipt.Sequence;
      });
      _readPending = false;
    }
  }
  private void JumpToLatest()
  {
    if (_messages.Count == 0) return;
    _nearBottom = true; _new.IsVisible = false;
    _history.ScrollTo(_messages[^1], position: ScrollToPosition.End, animate: false);
  }
  private async Task TakeLatest()
  {
    if (_hasLatestGap)
    {
      ClearSavedWindow();
      _nearBottom = true;
      await Fetch(true);
    }
    JumpToLatest();
  }
  private void ClearSavedWindow()
  {
    foreach (var row in _messages.Where(x => x.Message is not null).ToArray()) _messages.Remove(row);
    _saved.Clear(); _images.Clear(); _pageBoundaries.Clear(); _catchup.Clear(); _older = null; _hasLatestGap = false;
  }
  private void PruneOlderWindow()
  {
    var result = HistoryWindowBounds.Trim(_messages.Where(x => x.Message is not null).Select(x => x.Message!).ToArray(), 500, true);
    foreach (var id in result.EvictedIds)
      if (_saved.Remove(id, out var row)) _messages.Remove(row);
    _catchup.Evict(result.EvictedIds);
    _hasLatestGap |= result.HasNewerGap;
    if (_hasLatestGap) _new.IsVisible = true;
    while (_pageBoundaries.Count > 12) _pageBoundaries.Remove(_pageBoundaries.Keys.Last());
  }
  private async Task SendNew(byte[]? image, string? type, string? name)
  {
    await Run(async () =>
    {
      if (!CanSend) return;
      if (image is not null) { _pickedImage = image; _pickedType = type; _pickedName = name; }
      image ??= _pickedImage; type ??= _pickedType; name ??= _pickedName;
      var text = string.IsNullOrWhiteSpace(_composer.Text) ? null : _composer.Text.Trim();
      if (text is null && image is null) return;
      var accepted = _room.Kind == "Party" || _room.State == "Accepted" || _saved.Values.Select(x => x.Message!.SenderId).Distinct().Count() > 1;
      if (!accepted && _saved.Values.Any(x => x.IsOwn)) { Status.Text = SocialText.Get("social.introduction_wait"); return; }
      var draft = await _journal.StageAsync(Session.AccountId, _room.Id, text, null, Ct, image, type, name);
      if (!CanSend) return;
      _pickedImage = null; _pickedType = _pickedName = null;
      _composer.Text = "";
      var row = MessageRow.Draft(draft); _messages.Add(row); JumpToLatest();
      await Retry(row);
    });
  }
  private async Task Retry(MessageRow row)
  {
    if (row.Pending is not { } pending || !CanSend) return;
    row.State = SocialText.Get("social.pending");
    try
    {
      var result = await _sender.RetryAsync(pending, new Progress<string>(text => { if (Live) Status.Text = text; }), Ct);
      if (!CanSend) return;
      if (result.HttpStatus is 403 or 404) { RevokeAccess(); return; }
      if (result.Success && result.Data is { } saved)
      {
        _catchup.Acknowledged(saved); Merge(saved);
        Status.Text = SocialText.Get("social.saved"); JumpToLatest();
        await Fetch(false);
      }
      else { row.State = SocialText.Get("social.failed"); Status.Text = SocialText.Error(result.HttpStatus, result.Code); }
    }
    catch (HttpRequestException) { if (CanSend) row.State = SocialText.Get("social.offline_retry"); }
    catch (OperationCanceledException) { if (CanSend) row.State = SocialText.Get("social.unconfirmed"); }
    catch (SendJournalStorageException) { if (CanSend) row.State = SocialText.Get("social.failed"); throw; }
  }
  private async Task PickImage() => await Run(async () =>
  {
    if (!CanSend) return;
    if (_room.Kind == "Direct" && _room.State != "Accepted" && _saved.Values.Select(x => x.Message!.SenderId).Distinct().Count() < 2)
    { Status.Text = SocialText.Get("social.introduction_text"); return; }
    var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = SocialText.Get("social.private_photo"), FileTypes = FilePickerFileType.Images });
    if (file is null || !CanSend) return;
    var type = file.ContentType;
    if (type is not ("image/jpeg" or "image/png" or "image/webp")) { Status.Text = SocialText.Get("social.photo_types"); return; }
    await using var input = await file.OpenReadAsync();
    using var memory = new MemoryStream();
    var chunk = new byte[81920];
    int count;
    while ((count = await input.ReadAsync(chunk, Ct)) > 0)
    {
      if (memory.Length + count > 10 * 1024 * 1024) { Status.Text = SocialText.Get("social.private_size"); return; }
      await memory.WriteAsync(chunk.AsMemory(0, count), Ct);
    }
    await SendNew(memory.ToArray(), type, file.FileName);
  });
  private async Task RefreshVisibleReceipts()
  {
    foreach (var row in _messages.Skip(Math.Max(0, _first)).Take(15).Where(x => x.IsOwn && x.Message is not null))
    {
      var receipt = Data(await Api.ReceiptsAsync(_room.Id, row.Sequence, null, Ct));
      if (receipt is not null) row.State = receipt.ReadCount > 0 ? SocialText.Format("social.read_count", receipt.ReadCount, receipt.EligibleCount) : SocialText.Get("social.saved");
    }
  }
  private async void MessageSelected(object? sender, SelectionChangedEventArgs args)
  {
    if (args.CurrentSelection.FirstOrDefault() is not MessageRow row) return;
    _history.SelectedItem = null;
    if (row.Pending is not null) await Run(() => Retry(row));
    else if (row.IsOwn) await Run(async () => await Navigation.PushModalAsync(new ReceiptSheet(_room.Id, row.Sequence)));
  }
  private async Task Options() => await Run(async () =>
  {
    if (_party is { } party) { await Navigation.PushAsync(new PartyDetailPage(party)); return; }
    if (_room.OtherUserId is not { } target) { Status.Text = SocialText.Get("social.open_profile_safety"); return; }
    var action = await SocialUi.Pick(this, _room.Title, ["block", "report"], key => SocialText.Get("social." + key));
    if (action == "block")
    {
      if (Data(await Api.BlockAsync(target, Ct)) is not null) { ClearPrivateState(); await Navigation.PopAsync(); }
    }
    else if (action == "report")
    {
      var reason = await SocialUi.ReportReason(this, SocialText.Get("social.report_reason"));
      if (reason is null) return;
      if (Data(await Api.ReportAsync(new ReportUserCommand(target, _room.Id, null, reason, ""), Ct)) is not null) Status.Text = SocialText.Get("social.report_saved");
    }
  });
  internal async Task<byte[]> Image(Guid attachment, CancellationToken ct)
  {
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, Ct);
    ct = linked.Token;
    ct.ThrowIfCancellationRequested();
    if (!CanDisplayImage) throw new OperationCanceledException(ct);
    var generation = Generation;
    var bytes = await _images.GetAsync(attachment, Ct, ct, token => Api.ImageAsync(_room.Id, attachment, token));
    ct.ThrowIfCancellationRequested();
    if (!CanDisplayImage || !Session.Current(generation)) throw new OperationCanceledException(ct);
    return bytes;
  }
  private void Prune()
  {
    if (!_nearBottom) return;
    if (_saved.Count <= 500) return;
    var desired = _messages.Where(x => x.Message is not null).Skip(_saved.Count - 500).First().Sequence;
    var boundary = _pageBoundaries.FirstOrDefault(x => x.Key >= desired);
    if (boundary.Value is null) return;
    while (_messages.FirstOrDefault(x => x.Message is not null) is { } first && first.Sequence < boundary.Key)
    {
      var oldest = _messages.First(x => x.Message is not null);
      _messages.Remove(oldest); _saved.Remove(oldest.Message!.Id);
      _catchup.Evict([oldest.Message.Id]);
    }
    _older = boundary.Value;
    foreach (var key in _pageBoundaries.Keys.Where(x => x < boundary.Key).ToArray()) _pageBoundaries.Remove(key);
  }
  protected override void ClearPrivateState()
  {
    _messages.Clear(); _saved.Clear(); _images.Clear(); _pageBoundaries.Clear(); _catchup.Clear(); _composer.Text = ""; _pickedImage = null; _pickedType = _pickedName = null; _older = null; _hasLatestGap = false; _read.SetForeground(false); _ready = false;
  }
  private void RevokeAccess()
  {
    _accessRevoked = true;
    Active?.Cancel();
    ClearPrivateState();
    _composer.IsEnabled = _send.IsEnabled = _pick.IsEnabled = false;
    _new.IsVisible = false;
    Status.Text = SocialText.Get("social.access_revoked");
  }
  internal sealed class MessageRow : ObservableObject
  {
    public MessageDto? Message { get; private set; }
    public PendingSend? Pending { get; private set; }
    public Guid ClientId => Message?.ClientMessageId ?? Pending!.ClientMessageId;
    public long Sequence => Message?.Sequence ?? 0;
    public bool IsOwn { get; private set; }
    public string Text => Message?.Text ?? Pending?.Text ?? "";
    public bool HasImage => Message?.AttachmentId is not null || Pending?.UploadBytes is not null;
    public string Label { get; private set; } = "";
    private string _state = "";
    public string State { get => _state; set => SetProperty(ref _state, value); }
    public void Apply(MessageDto message) { Message = message; OnPropertyChanged(nameof(Text)); OnPropertyChanged(nameof(HasImage)); }
    public static MessageRow Saved(MessageDto message, bool own, bool party) => new() { Message = message, IsOwn = own,
      Label = $"{(party && !own ? $"{message.SenderDisplayName} · " : "")}{message.SavedAt.ToLocalTime():dd MMM · HH:mm}", State = own ? SocialText.Get("social.saved") : "" };
    public static MessageRow Draft(PendingSend draft) => new() { Pending = draft, IsOwn = true, State = SocialText.Get("social.pending") };
  }
}

internal sealed class ChatBubble : VerticalStackLayout
{
  private readonly ConversationPage _page;
  private CancellationTokenSource? _imageWork;
  private ConversationPage.MessageRow? _row;
  private readonly Label _label = SocialUi.Text("", 10), _text = SocialUi.Text("", 15), _state = SocialUi.Text("", 10);
  private readonly Image _image = new() { Aspect = Aspect.AspectFit, HeightRequest = 180, IsVisible = false };
  private readonly Border _bubble;
  internal ChatBubble(ConversationPage page)
  {
    _page = page; Spacing = 4; Margin = new Thickness(16, 10); MaximumWidthRequest = 330;
    _label.TextColor = _state.TextColor = SocialUi.Muted;
    _bubble = SocialUi.Card(new VerticalStackLayout { Spacing = 8, Children = { _image, _text } }, new Thickness(13));
    Children.Add(_label); Children.Add(_bubble); Children.Add(_state);
    BindingContextChanged += Bound;
    Unloaded += (_, _) => ClearBinding();
    Loaded += Bound;
  }
  private void ClearBinding()
  {
    _imageWork?.Cancel(); _imageWork?.Dispose(); _imageWork = null;
    if (_row is not null) _row.PropertyChanged -= RowChanged;
    _row = null; _image.Source = null; _image.IsVisible = false;
    _label.Text = _text.Text = _state.Text = "";
  }
  private async void Bound(object? sender, EventArgs args)
  {
    ClearBinding();
    if (BindingContext is not ConversationPage.MessageRow row) return;
    _row = row; _row.PropertyChanged += RowChanged;
    HorizontalOptions = row.IsOwn ? LayoutOptions.End : LayoutOptions.Start;
    _bubble.BackgroundColor = row.IsOwn ? SocialUi.Sky : SocialUi.Surface;
    _text.TextColor = row.IsOwn ? SocialUi.SkyInk : SocialUi.Ink;
    Refresh();
    if (row.Message?.AttachmentId is not { } attachment) return;
    _imageWork = CancellationTokenSource.CreateLinkedTokenSource(_page.ImageLifetime);
    var work = _imageWork;
    try
    {
      var bytes = await _page.Image(attachment, work.Token);
      if (work.IsCancellationRequested || !_page.CanDisplayImage || !ReferenceEquals(_row, row)) return;
      _image.Source = ImageSource.FromStream(() => new MemoryStream(bytes, false));
      _image.IsVisible = true;
    }
    catch (OperationCanceledException) { }
    catch (HttpRequestException) { if (!work.IsCancellationRequested && _page.CanDisplayImage && ReferenceEquals(_row, row)) _state.Text = SocialText.Get("social.private_unavailable"); }
  }
  private void RowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => Refresh();
  private void Refresh()
  {
    if (_row is null) return;
    if (!_row.HasImage) { _image.Source = null; _image.IsVisible = false; }
    _text.Text = _row.Text.Length > 0 ? _row.Text : _row.HasImage ? SocialText.Get("social.private_photo") : "";
    _label.Text = _row.Label; _state.Text = _row.State;
  }
}
