namespace Cozy.User.App.Features.Bookings;

using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Promotions;
using Cozy.Contracts.Features.Venues.GetVenue;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Bookings;
using Cozy.Mobile.Core.Realtime;
using Cozy.Mobile.Shared;
using static NightUi;

internal sealed partial class VenueNightPage : ContentPage
{
  private readonly Guid _venue;
  private readonly Guid _radarSession;
  private readonly string _name;
  private readonly NightSelection _draft;
  private readonly ICozyApi _api = ServiceHelper.Get<ICozyApi>();
  private readonly IAuthStore _auth = ServiceHelper.Get<IAuthStore>();
  private readonly PendingHoldStore _journal = new(Path.Combine(FileSystem.AppDataDirectory, "pending-holds"));
  private readonly SortedDictionary<DateOnly, BookingCalendarDay> _days = [];
  private readonly NightSurface _surface;
  private string _notice = "";
  private VenueSnapshotSession? _live;
  private GetVenueResponse? _profile;
  private DateTimeOffset _profileReadAt;
  private DateOnly? _next;
  private ScheduleGig[] _gigs = [];
  private string? _scheduleError;
  private string? _optionsError;
  private bool _choosing;
  private bool _acting;
  private bool _appending;
  private int _generation;
  private IReadOnlyList<PendingHold> _pending = [];
  private Guid? _owner;

  internal VenueNightPage(Guid venue, string name, Guid radarSession)
  {
    _venue = venue;
    _name = name;
    _radarSession = radarSession;
    _draft = new(venue);
    BackgroundColor = Color.FromArgb("#121113");
    Shell.SetNavBarIsVisible(this, false);
    Content = _surface = new NightSurface();
    Render();
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    _live = new VenueSnapshotSession(ServiceHelper.Get<IVenueUpdates>());
    _live.Watch([_venue]);
    _ = _live.RunAsync((_, token) => Task.WhenAll(RefreshProfileAsync(token), LoadAsync(token)));
  }
  protected override void OnDisappearing()
  {
    _generation++;
    _live?.Dispose();
    _live = null;
    base.OnDisappearing();
  }

  private async Task GoBackAsync()
  {
    if (_acting)
    {
      return;
    }

    if (!_choosing) { await Navigation.PopAsync(); return; }
    _choosing = false;
    Render();

  }

  protected override bool OnBackButtonPressed()
  {
    if (!_choosing && !_acting)
    {
      return base.OnBackButtonPressed();
    }

    _ = GoBackAsync();
    return true;
  }

  private async Task RefreshProfileAsync(CancellationToken token)
  {
    if (DateTimeOffset.UtcNow - _profileReadAt < TimeSpan.FromMinutes(1))
    {
      return;
    }

    var profile = await _api.GetVenueAsync(new(_venue), token);
    token.ThrowIfCancellationRequested();
    if (profile.Data is { } venue)
    {
      _profileReadAt = DateTimeOffset.UtcNow;
      _profile = venue;
      Render();
    }
  }

  private async Task LoadAsync(CancellationToken token)
  {
    var generation = _generation;
    try
    {
      var page = await _api.BookingCalendarAsync(_venue, cancellationToken: token);
      token.ThrowIfCancellationRequested();
      if (generation != _generation)
      {
        return;
      }

      if (page.Data is not { } calendar)
      {
        _optionsError = NightUi.Error(page);
        Render();
        return;
      }
      var firstPage = _days.Count == 0;
      foreach (var day in calendar.Days)
      {
        _days[day.ServiceDate] = day;
      }

      foreach (var date in _days.Keys.Where(x => x < calendar.ServiceToday || x > calendar.LastBookableDate).ToArray())
      {
        _days.Remove(date);
      }

      if (firstPage || _next <= calendar.NextFrom)
      {
        _next = calendar.NextFrom;
      }

      if (_draft.Date is null || !_days.ContainsKey(_draft.Date.Value))
      {
        if (_days.Count == 0) { Render(); return; }
        _draft.SelectDate(_days.Keys.First());
      }
      Render();
      var dateToLoad = _draft.Date!.Value;
      // Keep the entire night's inventory so guest count changes can use the same snapshot.
      var optionsTask = _api.BookingOptionsAsync(_venue, dateToLoad, null, token);
      var scheduleTask = _api.GetVenueScheduleAsync(new(_venue, dateToLoad, dateToLoad), token);
      await Task.WhenAll(optionsTask, scheduleTask);
      token.ThrowIfCancellationRequested();
      if (generation != _generation)
      {
        return;
      }

      var options = await optionsTask;
      var schedule = await scheduleTask;
      _scheduleError = schedule.UserMessage;
      _optionsError = options.UserMessage;
      _gigs = schedule.Data?.Gigs.Where(x => x.Date == dateToLoad).OrderBy(x => x.StartsNextDay).ThenBy(x => x.StartsAt).ToArray() ?? [];
      if (options.Data is { } available && _draft.Apply(available))
      {
        Message(T("SelectionChanged"));
      }
      Render();
      await LoadPendingAsync(token);
    }
    catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
    {
      if (generation != _generation)
      {
        return;
      }

      _optionsError = T("NetworkError");
      Render();
    }
  }

  private async Task LoadPendingAsync(CancellationToken token)
  {
    var me = await _auth.GetTokenAsync() is not null ? (await _api.GetMeAsync(token)).Data : null;
    token.ThrowIfCancellationRequested();
    _owner = me?.Id;
    var entries = me is null ? [] : _journal.Read(me.Id, _venue);
    if (_pending.SequenceEqual(entries))
    {
      return;
    }

    _pending = entries;
    Render();
  }

  private async Task AppendAsync()
  {
    if (_appending || _next is not { } from || _live is null)
    {
      return;
    }

    _appending = true;
    try
    {
      var page = await _api.BookingCalendarAsync(_venue, from);
      if (_live is null)
      {
        return;
      }

      if (page.Data is not { } calendar) { Message(NightUi.Error(page)); return; }
      foreach (var day in calendar.Days)
      {
        _days[day.ServiceDate] = day;
      }

      _next = calendar.NextFrom;
      Render();
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { Message(T("NetworkError")); }
    finally { _appending = false; }
  }

  private void SelectNight(DateOnly date)
  {
    if (date == _draft.Date || _acting)
    {
      return;
    }

    _draft.SelectDate(date);
    _gigs = [];
    _scheduleError = _optionsError = null;
    Message(ServiceDateLabel(date, longDate: true)!);
    Reload();
  }

  private void Reload()
  {
    _generation++;
    Render();
    _live?.Request(_venue);
  }

  private void Message(string text)
  {
    _notice = text;
    Render();
    if (_notice.Length > 0)
    {
      SemanticScreenReader.Default.Announce(text);
    }
  }

  private async Task ReserveAsync(PendingHold? retry = null)
  {
    if (_acting || _live is null || retry is null && (!_draft.CanReview || _optionsError is not null))
    {
      return;
    }

    _acting = true;
    Render();
    try
    {
      var intent = retry?.Request ?? _draft.CreateRequest();
      var me = await _api.GetMeAsync();
      if (me.Data is null)
      {
        if (me.HttpStatus is not (401 or 403)) { Message(NightUi.Error(me)); return; }
        if (!await NightSignIn.ShowAsync(this))
        {
          return;
        }

        me = await _api.GetMeAsync();
      }
      if (_live is null || me.Data is not { } customer || retry is not null && customer.Id != _owner)
      {
        return;
      }

      if (retry is null && (!_draft.CanReview || _optionsError is not null)) { Message(T("SelectionChanged")); return; }
      var entry = retry ?? _journal.Remember(customer.Id, intent, _draft.Deal?.Name ?? _draft.Table?.Code ?? _draft.Event?.Title ?? _name);
      _owner = customer.Id;
      _pending = _journal.Read(customer.Id, _venue);
      Render();
      var token = await _auth.GetTokenAsync();
      if (string.IsNullOrEmpty(token))
      {
        return;
      }

      var result = await _api.HoldAsync(entry.Request);
      if (token != await _auth.GetTokenAsync())
      {
        return;
      }

      if (result.Success || result.HttpStatus is 400 or 404 or 409 or 422)
      {
        _journal.Complete(customer.Id, entry.Request);
        _pending = _journal.Read(customer.Id, _venue);
      }
      if (_live is null)
      {
        return;
      }

      if (result.Data is not { } item)
      {
        Message(NightUi.Error(result));
        Reload();
        return;
      }
      await Navigation.PushAsync(new BookingDetailPage(item));
    }
    finally
    {
      _acting = false;
      Render();
    }
  }
}
