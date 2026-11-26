namespace Cozy.User.App.Features.Bookings;

using Cozy.Contracts.Features.Promotions;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Bookings;
using Cozy.Mobile.Core.Realtime;
using Cozy.Mobile.Shared;

public partial class BookingsPage : ContentPage
{
  private readonly ICozyApi _api = ServiceHelper.Get<ICozyApi>();
  private readonly IAuthStore _auth = ServiceHelper.Get<IAuthStore>();
  private readonly PendingHoldStore _requests = new(Path.Combine(FileSystem.AppDataDirectory, "pending-holds"));
  private IReadOnlyList<PendingHold> _pending = [];
  private string? _accountToken;
  private Guid? _account;
  private readonly Guid? _venueId;
  private readonly Guid _sessionId;
  private readonly Dictionary<Guid, PublicOffer> _expanded = [];
  private readonly HashSet<Guid> _clicked = [];
  private readonly Dictionary<string, ChoiceRow> _choices = [];
  private readonly Dictionary<string, (object Data, View View)> _cards = [];
  private VenueSnapshotSession? _visible;
  private bool _acting;
  private Guid[] _watch = [];
  private HistorySnapshot? _history;
  private object? _historyBackdrop;
  private readonly NightSurface? _historyDocument;
  private Dictionary<Guid, BookingItem> _liveBookings = [];
  private Dictionary<Guid, BookingNotification> _notices = [];
  private Guid? _legacyDetail;

  private sealed record CardItem(string Key, object Data, Func<View> Build);

  public BookingsPage(Guid? venueId = null, string? venueName = null, Guid? sessionId = null, object? historyBackdrop = null)
  {
    InitializeComponent();
    _venueId = venueId;
    _historyBackdrop = historyBackdrop;
    _sessionId = sessionId ?? Guid.NewGuid();
    Title = venueId.HasValue ? BookingText.Get("VenueTitle", venueName) : "การจองและสิทธิ์ของฉัน";
    PageTitle.Text = venueId.HasValue ? Title : NightUi.T("MyBookings");
    BackButton.Text = "‹  " + NightUi.T("Back");
    Status.Text = NightUi.T("Loading");
    if (venueId.HasValue)
    {
      _watch = [venueId.Value];
    }
    else
    {
      Shell.SetNavBarIsVisible(this, false);
      Shell.SetTabBarIsVisible(this, false);
      _historyDocument = new NightSurface();
      BookingHost.Add(_historyDocument);
      PresentHistory("loading", NightUi.T("Loading"), []);
    }
  }

  private async void OnBackClicked(object? sender, EventArgs e) => await BackAsync();

  private async Task BackAsync()
  {
    if (_legacyDetail.HasValue)
    {
      _legacyDetail = null;
      PresentHistory("online", "", _liveBookings.Values.Select(Summarize));
      return;
    }
    if (Navigation.NavigationStack.Count > 1)
    {
      await Navigation.PopAsync();
    }
    else
    {
      await Shell.Current.GoToAsync("//radar");
    }
  }

  protected override bool OnBackButtonPressed()
  {
    if (!_legacyDetail.HasValue)
    {
      return base.OnBackButtonPressed();
    }
    _ = BackAsync();
    return true;
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    if (Window is { } window)
    {
      window.Stopped += Suspend;
      window.Resumed += Resume;
    }
    StartUpdates();
  }

  private void Suspend(object? sender, EventArgs e) => StopUpdates();
  private void Resume(object? sender, EventArgs e) => StartUpdates();

  private void StartUpdates()
  {
    if (_visible is not null)
    {
      return;
    }

    var visible = _visible = new VenueSnapshotSession(ServiceHelper.Get<IVenueUpdates>());
    if (_historyDocument != null)
    {
      PresentHistory("loading", NightUi.T("Loading"), []);
    }
    visible.Watch(_watch);
    _ = visible.RunAsync((_, token) => RefreshAsync(token));
  }

  private void StopUpdates()
  {
    _visible?.Dispose();
    _visible = null;
  }

  protected override void OnDisappearing()
  {
    StopUpdates();
    if (Window is { } window)
    {
      window.Stopped -= Suspend;
      window.Resumed -= Resume;
    }
    base.OnDisappearing();
  }

  private async Task RefreshAsync(CancellationToken token)
  {
    var verifiedHistoryAccount = false;
    try
    {
      if (_venueId is Guid venue)
      {
        await LoadAccountAsync(venue, token);
        token.ThrowIfCancellationRequested();
        if (_cards.Count == 0 && _pending.Count > 0)
        {
          var recovery = new List<CardItem>();
          AddRecoveryCards(recovery);
          ApplyCards(recovery);
        }
        var offersTask = _api.GetOffersAsync(venue, token);
        var tablesTask = _api.GetTablesAsync(venue, token);
        var ticketsTask = _api.GetTicketsAsync(venue, token);
        var prefTask = _api.GetNotificationPreferenceAsync(venue, token);
        await Task.WhenAll(offersTask, tablesTask, ticketsTask, prefTask);
        token.ThrowIfCancellationRequested();
        var offers = await offersTask;
        var tables = await tablesTask;
        var tickets = await ticketsTask;
        if (!offers.Success || !tables.Success || !tickets.Success)
        {
          Status.Text = offers.UserMessage ?? tables.UserMessage ?? tickets.UserMessage;
          return;
        }
        RenderVenue(venue, offers.Data ?? [], tables.Data ?? [], tickets.Data ?? [], (await prefTask).Data);
      }
      else
      {
        var key = await CheckoutRecovery.KeyAsync();
        token.ThrowIfCancellationRequested();
        verifiedHistoryAccount = key != null;
        if (_accountToken != key)
        {
          if (_accountToken != null)
          {
            _historyBackdrop = null;
          }
          _accountToken = key;
          _history = null;
          _liveBookings.Clear();
          _notices.Clear();
          _legacyDetail = null;
          ApplyCards([]);
          PresentHistory("loading", NightUi.T("Loading"), []);
          if (key is not null && await SecureStorage.Default.GetAsync("history." + key) is { } snapshot)
          {
            _history = System.Text.Json.JsonSerializer.Deserialize<HistorySnapshot>(snapshot);
          }
        }
        if (key is null) { SignedOut(); return; }
        var bookingsTask = _api.GetBookingsAsync(token);
        var inboxTask = _api.GetBookingNotificationsAsync(token);
        await Task.WhenAll(bookingsTask, inboxTask);
        token.ThrowIfCancellationRequested();
        if (key != await CheckoutRecovery.KeyAsync())
        {
          token.ThrowIfCancellationRequested();
          _historyBackdrop = null;
          _visible?.Request(null);
          return;
        }
        token.ThrowIfCancellationRequested();
        var bookings = await bookingsTask;
        var inbox = await inboxTask;
        if (bookings.HttpStatus is 401 or 403)
        {
          _history = null;
          SecureStorage.Default.Remove("history." + key);
          SignedOut();
          return;
        }
        if (!bookings.Success)
        {
          ShowOffline(bookings.UserMessage);
          return;
        }
        _history = new(DateTimeOffset.UtcNow, (bookings.Data ?? []).Select(Summarize).ToArray());
        RenderBookings(bookings.Data ?? [], inbox.Data ?? [], inbox.Success ? "" : inbox.UserMessage ?? NightUi.T("NetworkError"));
        await SecureStorage.Default.SetAsync("history." + key, System.Text.Json.JsonSerializer.Serialize(_history));
      }
    }
    catch (OperationCanceledException) when (!token.IsCancellationRequested)
    {
      await RecoverOfflineAsync(token);
    }
    catch (HttpRequestException) when (!token.IsCancellationRequested)
    {
      await RecoverOfflineAsync(token);
    }
    catch (Exception ex) when (IsStorageFailure(ex))
    {
      if (_historyDocument != null)
      {
        if (!verifiedHistoryAccount)
        {
          SignedOut();
        }
        PresentHistory(verifiedHistoryAccount && _liveBookings.Count > 0 ? "online" : "offline",
          BookingText.Get("RequestStorageFailure"), verifiedHistoryAccount ? _history?.Rows ?? [] : []);
      }
      else
      {
        Status.Text = BookingText.Get("RequestStorageFailure");
      }
    }
  }

  private sealed record HistoryRow(Guid Id, string Name, DateOnly? ServiceDate, BookingState State, string? Reference,
    string? Title = null, string? TableCode = null, int? Guests = null, int? Tickets = null, decimal? Amount = null, string? Currency = null);
  private sealed record HistorySnapshot(DateTimeOffset Updated, HistoryRow[] Rows);

  private async Task RecoverOfflineAsync(CancellationToken token)
  {
    if (_historyDocument != null)
    {
      try
      {
        var key = await CheckoutRecovery.KeyAsync();
        token.ThrowIfCancellationRequested();
        if (key == null || key != _accountToken)
        {
          SignedOut();
          return;
        }
      }
      catch (Exception ex) when (IsStorageFailure(ex))
      {
        SignedOut();
        PresentHistory("offline", BookingText.Get("RequestStorageFailure"), []);
        return;
      }
    }
    ShowOffline(NightUi.T("NetworkError"));
  }

  private void SignedOut()
  {
    _historyBackdrop = null;
    _history = null;
    _legacyDetail = null;
    _liveBookings.Clear();
    _notices.Clear();
    _watch = [];
    _visible?.Watch(_watch);
    ApplyCards([]);
    PresentHistory("signedOut", NightUi.T("HistorySignIn"), []);
  }

  private void ShowOffline(string? error)
  {
    if (_venueId is not null)
    {
      Status.Text = error ?? NightUi.T("NetworkError");
      return;
    }
    _liveBookings.Clear();
    _notices.Clear();
    _legacyDetail = null;
    ApplyCards([]);
    var status = _history is { } history ? NightUi.T("CachedAt", history.Updated.ToLocalTime()) : error ?? NightUi.T("NetworkError");
    PresentHistory("offline", status, _history?.Rows ?? []);
  }

  private static bool IsStorageFailure(Exception ex) =>
    ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException;

  private async Task LoadAccountAsync(Guid venue, CancellationToken token)
  {
    var access = await _auth.GetTokenAsync();
    token.ThrowIfCancellationRequested();
    if (_accountToken != access)
    {
      _accountToken = access;
      _account = null;
      _pending = [];
      _choices.Clear();
      _cards.Clear();
      Items.Children.Clear();
    }
    if (access is not null && _account is null)
    {
      // This binding is established by /me. A restart offline can recover only this credential's own journal.
      var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(access)));
      const string bindingKey = "cozy.booking-account";
      var binding = Preferences.Default.Get(bindingKey, "").Split(':');
      if (binding.Length == 2 && binding[0] == fingerprint && Guid.TryParse(binding[1], out var known))
      {
        _account = known;
      }
      else
      {
        var me = await _api.GetMeAsync(token);
        token.ThrowIfCancellationRequested();
        if (me.Data is { } user)
        {
          _account = user.Id;
          Preferences.Default.Set(bindingKey, $"{fingerprint}:{user.Id:N}");
        }
      }
    }
    _pending = _account is Guid owner ? _requests.Read(owner, venue) : [];
  }

  private void RenderVenue(Guid venue, PublicOffer[] offers, OfferTable[] tables, TicketOption[] tickets,
    NotificationPreference? preference)
  {
    var cards = new List<CardItem>();
    var availableOffers = offers.Select(offer => offer.Id).ToHashSet();
    var closed = _expanded.Values.Where(offer => !availableOffers.Contains(offer.Id)).ToArray();
    foreach (var offer in offers.Concat(closed))
    {
      var expanded = _expanded.ContainsKey(offer.Id);
      if (expanded)
      {
        _expanded[offer.Id] = offer;
      }

      var available = availableOffers.Contains(offer.Id) ? Math.Min(offer.Remaining ?? offer.Available, offer.Available) : 0;
      var summary = expanded
        ? $"{offer.Description}\n{offer.Terms}\nผู้สนับสนุน {offer.Sponsor}\nรับสิทธิ์ถึง {offer.EndsAt.ToLocalTime():g} · เหลือ {available}\nใช้สิทธิ์ {offer.UseFrom.ToLocalTime():g} – {offer.UseUntil.ToLocalTime():g}"
        : $"{offer.Description} · รับสิทธิ์ถึง {offer.EndsAt.ToLocalTime():t}";
      cards.Add(new($"offer-{offer.Id}", (offer.Name, summary, expanded), () =>
      {
        var card = Card(offer.Name);
        card.Add(new Label { Text = summary });
        if (!expanded)
        {
          ActionButton(card, "ดูรายละเอียดดีล", async () =>
          {
            _expanded[offer.Id] = offer;
            if (_clicked.Add(offer.Id))
            {
              await _api.RecordEngagementAsync(offer.Id, new(EngagementKind.Click, Guid.NewGuid(), _sessionId));
            }
          });
        }

        return card;
      }));
      if (!expanded)
      {
        continue;
      }

      if (offer.TicketTypeId.HasValue)
      {
        AddChoice(cards, offer.Id, null, null, BookingText.Get("DealTicket"), offer.Terms,
          offer.TicketOriginalPrice ?? 0, offer.TicketPrice ?? 0, available);
      }
      else
      {
        foreach (var table in offer.Tables)
        {
          AddTable(cards, offer.Id, table, offer.Terms, available > 0 ? 1 : 0);
        }
      }
    }
    foreach (var table in tables)
    {
      AddTable(cards, null, table, "", 1);
    }

    foreach (var ticket in tickets)
    {
      var title = string.Join(" · ", new[] { BookingText.Get("RegularTicket", ticket.Name), ticket.GigTitle,
        ticket.StartsAtUtc?.ToLocalTime().ToString("g") }.Where(value => !string.IsNullOrWhiteSpace(value)));
      AddChoice(cards, null, null, ticket.Id, title, "", ticket.Price, ticket.Price, ticket.Available);
    }

    var visibleKeys = cards.Select(card => card.Key).ToHashSet();
    foreach (var (key, row) in _choices.ToArray())
    {
      if (visibleKeys.Contains(key))
      {
        continue;
      }

      if (row.HasUserInput)
      {
        row.SetUnavailable();
        cards.Add(new(key, row, () => row));
      }
      else
      {
        _choices.Remove(key);
      }
    }
    AddRecoveryCards(cards);
    if (preference is { } pref)
    {
      cards.Add(new("preferences", pref, () =>
      {
        var settings = Card("การแจ้งเตือนการจองของสาขานี้");
        ActionButton(settings, pref.Enabled ? "ปิดการแจ้งเตือนในแอป" : "เปิดการแจ้งเตือนในแอป", async () =>
        {
          var result = await _api.SetNotificationPreferenceAsync(venue, new(!pref.Enabled, pref.Version));
          if (!result.Success)
          {
            await DisplayAlertAsync("แก้ไขไม่ได้", result.UserMessage ?? "", "ปิด");
          }
        });
        return settings;
      }));
    }
    Status.Text = offers.Length + tables.Length + tickets.Length == 0 ? BookingText.Get("EmptyVenue") : "";
    ApplyCards(cards);
  }

  private void AddRecoveryCards(List<CardItem> cards)
  {
    if (_account is not Guid owner)
    {
      return;
    }
    foreach (var pending in _pending)
    {
      var input = pending.Request;
      var product = ChoiceKey(input.DealId, input.InventoryId, input.TicketTypeId);
      if (cards.Any(card => card.Key == product) && _choices[product].Draft.Quantity == input.Quantity)
      {
        continue;
      }
      cards.Add(new($"retry-{input.RequestKey}", pending, () =>
      {
        var card = Card(BookingText.Get("PendingProduct", pending.ProductName, input.Quantity));
        ActionButton(card, BookingText.Get("RetryHold"), () => SendPendingAsync(owner, pending));
        return card;
      }));
    }
  }

  private static string ChoiceKey(Guid? deal, Guid? table, Guid? ticket) => $"choice-{deal}-{table}-{ticket}";

  private void AddTable(List<CardItem> cards, Guid? deal, OfferTable table, string terms, int available) =>
    AddChoice(cards, deal, table.Id, null, BookingText.Get("TableTitle", table.TableCode, table.Zone, table.Capacity, table.StartsAt.ToLocalTime()),
      terms, table.OriginalPrice, table.Price, available);

  private void AddChoice(List<CardItem> cards, Guid? deal, Guid? table, Guid? ticket, string title,
    string terms, decimal originalPrice, decimal price, int available)
  {
    var key = ChoiceKey(deal, table, ticket);
    if (!_choices.TryGetValue(key, out var row))
    {
      var draft = new ReservationDraft(_venueId!.Value, deal, table, ticket);
      foreach (var entry in _pending.Where(p => p.Request.DealId == deal && p.Request.InventoryId == table
        && p.Request.TicketTypeId == ticket))
      {
        draft.Restore(entry.Request);
        draft.Quantity = entry.Request.Quantity;
      }
      _choices[key] = row = new ChoiceRow(draft, table is null, (choice, retry) =>
        RunActionAsync(() => ReserveAsync(choice, retry)));
    }
    row.Update(title, terms, originalPrice, price, available);
    cards.Add(new(key, row, () => row));
  }

  private async Task ReserveAsync(ChoiceRow row, bool retry)
  {
    var owner = _account;
    if (owner is null)
    {
      await DisplayAlertAsync("จองไม่ได้", BookingText.Get("BookingSignIn"), "ปิด");
      return;
    }
    row.HasUserInput = true;
    var draft = row.Draft;
    var qty = draft.Quantity;
    var price = row.Price;
    var terms = row.Terms;
    if (!retry)
    {
      if (!draft.CanReserve)
      {
        return;
      }

      if (!await DisplayAlertAsync("ยืนยันการจองชั่วคราว", BookingText.Get("ConfirmOrder", row.Title, qty, qty * price, terms), "จอง", "กลับ"))
      {
        return;
      }

      if (_visible is null)
      {
        return;
      }

      if (!draft.CanReserve || qty != draft.Quantity || price != row.Price || terms != row.Terms)
      {
        await DisplayAlertAsync(BookingText.Get("ChangedSelection"), BookingText.Get("CheckQuantityAndPrice"), "ปิด");
        return;
      }
    }
    else if (!draft.HasPendingAttempt)
    {
      return;
    }

    if (_accountToken != await _auth.GetTokenAsync() || _visible is null)
    {
      return;
    }
    var request = draft.GetRequest();
    var pending = _requests.Remember(owner.Value, request, row.Title);
    draft.Restore(pending.Request);
    await SendPendingAsync(owner.Value, pending);
  }

  private async Task SendPendingAsync(Guid owner, PendingHold pending)
  {
    if (_account != owner || _accountToken != await _auth.GetTokenAsync() || _visible is null)
    {
      return;
    }
    var request = pending.Request;
    var result = await _api.HoldAsync(request);
    if (_account != owner || _accountToken != await _auth.GetTokenAsync())
    {
      return;
    }

    if (!result.Success || result.Data is null)
    {
      // A server or transport failure may have happened after the hold committed.
      if (result.HttpStatus is 400 or 404 or 409 or 422)
      {
        Complete(owner, request);
      }

      if (_visible is not null)
      {
        await DisplayAlertAsync("จองไม่ได้", result.UserMessage ?? "", "ปิด");
      }

      return;
    }
    Complete(owner, request);
    if (_visible is not null)
    {
      await Navigation.PushAsync(new BookingDetailPage(result.Data));
    }
  }

  private void Complete(Guid owner, HoldInput input)
  {
    _requests.Complete(owner, input);
    if (_account == owner && _choices.TryGetValue(ChoiceKey(input.DealId, input.InventoryId, input.TicketTypeId), out var row))
    {
      row.Draft.Complete(input);
    }
  }

  private static HistoryRow Summarize(BookingItem item)
  {
    var tickets = item.ProductKind == Cozy.Contracts.Features.Bookings.BookingProductKind.Tickets
      ? item.Lines?.Sum(line => line.Quantity) : null;
    return new(item.Id, item.VenueName ?? item.Name, item.ServiceDate, item.State, item.Reference,
      item.Name, item.TableCode, item.PartySize, tickets, item.State == BookingState.Confirmed ? item.PaidAmount : item.Price,
      item.Money?.Currency ?? "THB");
  }

  private void RenderBookings(BookingItem[] bookings, BookingNotification[] inbox, string status)
  {
    _watch = bookings.Select(b => b.VenueId).Concat(inbox.Select(n => n.VenueId)).Distinct().ToArray();
    _visible?.Watch(_watch);
    _liveBookings = bookings.ToDictionary(b => b.Id);
    _notices = inbox.ToDictionary(n => n.Id);
    if (_legacyDetail is Guid open && _liveBookings.TryGetValue(open, out var legacy) && legacy.ProductKind == null)
    {
      ShowLegacyDetail(legacy);
      return;
    }
    _legacyDetail = null;
    PresentHistory("online", status, bookings.Select(Summarize));
  }

  private void PresentHistory(string mode, string status, IEnumerable<HistoryRow> rows)
  {
    if (_historyDocument == null)
    {
      return;
    }
    LegacyContent.IsVisible = false;
    BookingHost.SafeAreaEdges = SafeAreaEdges.None;
    _historyDocument.IsVisible = true;
    RenderHistory(mode, status, rows);

  }

  private void ShowLegacyDetail(BookingItem item)
  {
    BookingHost.SafeAreaEdges = SafeAreaEdges.Default;
    _legacyDetail = item.Id;
    _historyDocument!.IsVisible = false;
    LegacyContent.IsVisible = true;
    PageTitle.Text = item.VenueName ?? item.Name;
    Status.Text = "";
    ApplyCards([new CardItem($"legacy-{item.Id}", item, () => BookingCard(item))]);
  }

  private async Task HistoryActionAsync(string action, string value)
  {
    if (_acting || _visible == null)
    {
      return;
    }
    switch (action)
    {
      case "back":
        await BackAsync();
        return;
      case "radar":
        await Navigation.PopToRootAsync(false);
        await Shell.Current.GoToAsync("//radar");
        return;
      case "retry":
        _visible.Request(null);
        return;
      case "login":
        await RunActionAsync(async () => { await NightSignIn.ShowAsync(this); });
        return;
    }
    if (!Guid.TryParse(value, out var id) || _accountToken == null)
    {
      return;
    }
    if (_accountToken != await CheckoutRecovery.KeyAsync())
    {
      SignedOut();
      _visible?.Request(null);
      return;
    }
    if (_visible == null)
    {
      return;
    }
    if (action == "open" && _liveBookings.TryGetValue(id, out var booking))
    {
      if (booking.ProductKind.HasValue || booking.State == BookingState.Held || booking.PaymentMethod == "PromptPay")
      {
        await RunActionAsync(() => Navigation.PushAsync(new BookingDetailPage(booking)));
      }
      else
      {
        ShowLegacyDetail(booking);
      }
    }
    else if (action == "read" && _notices.TryGetValue(id, out var notice) && notice.ReadAt == null)
    {
      await RunActionAsync(async () =>
      {
        var result = await _api.ReadBookingNotificationAsync(id);
        if (!result.Success && _visible != null)
        {
          await DisplayAlertAsync(NightUi.T("TryAgain"), result.UserMessage ?? NightUi.T("NetworkError"), NightUi.T("Close"));
        }
      });
    }
  }

  private void ApplyCards(List<CardItem> cards)
  {
    var ids = cards.Select(card => card.Key).ToHashSet();
    foreach (var (key, old) in _cards.Where(pair => !ids.Contains(pair.Key)).ToArray())
    {
      Items.Children.Remove(old.View);
      _cards.Remove(key);
    }
    for (var index = 0; index < cards.Count; index++)
    {
      var card = cards[index];
      if (!_cards.TryGetValue(card.Key, out var old) || !Equals(old.Data, card.Data))
      {
        var replacement = card.Build();
        if (old.View is not null)
        {
          Items.Children.Remove(old.View);
        }

        Items.Children.Insert(index, replacement);
        _cards[card.Key] = (card.Data, replacement);
      }
      else if (!ReferenceEquals(Items.Children[index], old.View))
      {
        Items.Children.Remove(old.View);
        Items.Children.Insert(index, old.View);
      }
    }
  }

  private View BookingCard(BookingItem item)
  {
    var card = Card(item.DealId is null && item.TableCode is not null ? $"โต๊ะ {item.TableCode}" : item.Name);
    var state = item.State switch
    {
      BookingState.Held => $"รอชำระเงิน · เหลือ {Math.Max(0, (int)Math.Ceiling((item.ExpiresAt - DateTimeOffset.UtcNow).TotalMinutes))} นาที · {item.ExpiresAt.ToLocalTime():t}",
      BookingState.Confirmed => item.RedeemedAt.HasValue ? "ใช้สิทธิ์แล้ว" : "ยืนยันแล้ว",
      BookingState.Expired => "หมดเวลาจอง",
      BookingState.Failed => "ชำระเงินไม่สำเร็จ",
      _ => "รอตรวจสอบยอดเงิน"
    };
    card.Add(new Label { Text = $"{state} · {item.TableCode}\n฿{item.OriginalPrice:N0} → ฿{item.Price:N0}\n{item.Terms}\nใช้ได้ {item.UseFrom.ToLocalTime():g} – {item.UseUntil.ToLocalTime():g}\n{item.Sponsor}" });
    if (!string.IsNullOrEmpty(item.BenefitCode))
    {
      card.Add(new Label { Text = $"รหัสแสดงหน้าร้าน  {item.BenefitCode}", FontAttributes = FontAttributes.Bold });
      if (item.RedeemedAt is null && item.UseUntil > DateTimeOffset.UtcNow)
      {
        card.Add(CodeImage(item.BenefitCode, "QR สำหรับแสดงให้พนักงานตรวจสิทธิ์"));
      }
    }
    if (item.State == BookingState.Confirmed && item.TicketCodes is { Count: > 0 } codes)
    {
      card.Add(new Label { Text = BookingText.Get("AdmissionTickets"), FontAttributes = FontAttributes.Bold });
      foreach (var (code, index) in codes.Select((code, index) => (code, index + 1)))
      {
        var ticket = new VerticalStackLayout();
        var toggle = new Button { Text = BookingText.Get("AdmissionCode", index, code) };
        Image? image = null;
        toggle.Clicked += (_, _) =>
        {
          if (image is null)
          {
            image = CodeImage(code, BookingText.Get("AdmissionQr", index));
            ticket.Add(image);
          }
          else
          {
            image.IsVisible = !image.IsVisible;
          }
        };
        ticket.Add(toggle);
        card.Add(ticket);
      }
    }
    if (item.State == BookingState.Held && item.ExpiresAt > DateTimeOffset.UtcNow)
    {
      ActionButton(card, "ชำระเงิน", async () =>
      {
        await Navigation.PushAsync(new BookingDetailPage(item));
      });
    }
    return card;
  }

  private static VerticalStackLayout Card(string title)
  {
    var layout = new VerticalStackLayout { Spacing = 8 };
    layout.Add(new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold });
    return layout;
  }

  internal static Image CodeImage(string code, string description)
  {
    var bytes = CodeBytes(code);
    var image = new Image { WidthRequest = 200, HeightRequest = 200, Source = ImageSource.FromStream(() => new MemoryStream(bytes)) };
    SemanticProperties.SetDescription(image, description);
    return image;
  }

  internal static byte[] CodeBytes(string code)
  {
    using var data = QRCoder.QRCodeGenerator.GenerateQrCode(code, QRCoder.QRCodeGenerator.ECCLevel.M);
    using var qr = new QRCoder.PngByteQRCode(data);
    return qr.GetGraphic(8);
  }

  private void ActionButton(VerticalStackLayout card, string title, Func<Task> action)
  {
    var button = new Button { Text = title };
    button.Clicked += async (_, _) => await RunActionAsync(action);
    card.Add(button);
  }

  private async Task RunActionAsync(Func<Task> action)
  {
    if (_acting || _visible is null)
    {
      return;
    }

    _acting = true;
    try { await action(); }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
    {
      if (_visible is not null)
      {
        await DisplayAlertAsync("เชื่อมต่อไม่สำเร็จ", "กรุณาลองอีกครั้ง", "ปิด");
      }
    }
    catch (Exception ex) when (IsStorageFailure(ex))
    {
      if (_visible is not null)
      {
        await DisplayAlertAsync("จองไม่ได้", BookingText.Get("RequestStorageFailure"), "ปิด");
      }
    }
    finally
    {
      _acting = false;
      foreach (var row in _choices.Values)
      {
        row.UpdateStatus();
      }

      _visible?.Request(_venueId);
    }
  }
}
