namespace Cozy.User.App.Features.Bookings;

using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Realtime;
using Cozy.Mobile.Shared;
using Cozy.User.App.Features.Authentication;
using System.Diagnostics.CodeAnalysis;
using static NightUi;

internal sealed partial class BookingDetailPage : ContentPage
{
  private readonly ICozyApi _api = ServiceHelper.Get<ICozyApi>();
  private BookingItem _item;
  private readonly NightSurface _surface;
  private readonly BookingCheckoutModel form = new();
  private string _email { get => form.Email; set => form.Email = value; }
  private string _status = "";
  private string _name { get => form.Name; set => form.Name = value; }
  private bool _consent { get => form.Consent; set => form.Consent = value; }
  private bool _denied;
  private string Status { set { _status = value; Render(); } }
  private CancellationTokenSource? _visible;
  private VenueSnapshotSession? _updates;
  private DateTimeOffset _serverAnchor;
  private long _anchorTicks;
  private bool _busy;
  private bool _uncertain;
  private bool _loaded;
  private bool _polling;
  private string? _returnKey;
  private string? _ownerKey;
  internal Guid BookingId => _item.Id;

  internal Task CheckReturnAsync() => _visible is { } live ? CheckAsync(live.Token) : Task.CompletedTask;

  internal BookingDetailPage(BookingItem item)
  {
    _item = item;
    AnchorClock();
    _name = item.BookingName ?? "";
    _email = item.PaymentEmail ?? "";
    BackgroundColor = Color.FromArgb("#111112");
    Shell.SetNavBarIsVisible(this, false);
    Content = _surface = new NightSurface { IsVisible = false };
    Render();
  }

  private bool Unstarted => _item.State == BookingState.Held && _item.AcceptedAt is null && _item.PaymentState == "Unpaid" && !_uncertain;
  private bool Processing => _item.State == BookingState.Held && !Unstarted;
  private DateTimeOffset Now => _serverAnchor + System.Diagnostics.Stopwatch.GetElapsedTime(_anchorTicks);
  private void AnchorClock()
  {
    _serverAnchor = _item.ServerNow ?? DateTimeOffset.UtcNow;
    _anchorTicks = System.Diagnostics.Stopwatch.GetTimestamp();
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    if (Window is { } window) { window.Stopped += Stopped; window.Resumed += Resumed; }
    Start();
  }
  protected override void OnDisappearing()
  {
    Stop();
    if (Window is { } window) { window.Stopped -= Stopped; window.Resumed -= Resumed; }
    base.OnDisappearing();
  }
  private void Stopped(object? sender, EventArgs e) => Stop();
  private void Resumed(object? sender, EventArgs e) => Start();
  private void Start()
  {
    if (_visible is not null)
    {
      return;
    }

    _visible = new();
    _loaded = false;
    _ = TickClockAsync(_visible.Token);
    _updates = new VenueSnapshotSession(ServiceHelper.Get<IVenueUpdates>());
    _updates.Watch([_item.VenueId]);
    _ = _updates.RunAsync((_, token) => CheckAsync(token));
  }
  private void Stop()
  {
    _loaded = false;
    _surface.CloseOverlay();
    _surface.IsVisible = false;
    _updates?.Dispose();
    _updates = null;
    _visible?.Cancel();
    _visible?.Dispose();
    _visible = null;
  }

  private void Update(BookingItem value)
  {
    var previousCodes = Codes().ToArray();
    if (_item.PolicyVersion != value.PolicyVersion || _item.Money != value.Money || _item.Terms != value.Terms)
    {
      _consent = false;
    }

    _item = value;
    if (passOpen && !previousCodes.SequenceEqual(Codes()))
    {
      _surface.CloseOverlay();
      passOpen = false;
    }
    _denied = false;
    _loaded = true;
    _uncertain = false;
    AnchorClock();
    if (_item.State != BookingState.Held && _returnKey is not null)
    {
      Preferences.Default.Remove(_returnKey);
    }

    Render();
  }

  private async Task CheckAsync(CancellationToken token)
  {
    if (_polling)
    {
      return;
    }

    _polling = true;
    try
    {
      if (!await VerifyOwnerAsync())
      {
        return;
      }

      token.ThrowIfCancellationRequested();
      _surface.IsVisible = true;
      Render();
      for (var attempt = 0; attempt < 7; attempt++)
      {
        token.ThrowIfCancellationRequested();
        var result = await _api.GetBookingAsync(_item.Id, token);
        token.ThrowIfCancellationRequested();
        if (!await VerifyOwnerAsync())
        {
          return;
        }

        if (result.Data is { } refreshed)
        {
          var status = _status;
          Update(refreshed);
          if (!Processing) { if (status == T("NetworkError")) { Status = ""; } return; }
        }
        else
        {
          Status = NightUi.Error(result);
          if (result.HttpStatus is 401 or 403 or 404)
          {
            _loaded = false;
            _denied = true;
            Render();
            return;
          }
          if (!Processing)
          {
            return;
          }
        }
        if (attempt < 6)
        {
          await Task.Delay(TimeSpan.FromSeconds(Math.Min(20, 1 << attempt)), token);
        }
      }
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { Status = T("NetworkError"); }
    finally
    {
      _polling = false;
      if (token.IsCancellationRequested && _visible is { } current && !current.IsCancellationRequested)
      {
        _ = CheckAsync(current.Token);
      }
    }
  }

  private async Task<bool> VerifyOwnerAsync()
  {
    string? key;
    try
    {
      key = await CheckoutRecovery.KeyAsync();
    }
    catch (AuthStoreException)
    {
      Status = AuthText.Get("auth.error.storage.failed");
      return false;
    }
    if (key is null || (_ownerKey is not null && key != _ownerKey))
    {
      _denied = true;
      _loaded = false;
      _surface.CloseOverlay();
      _surface.IsVisible = true;
      Status = T("SignIn");
      return false;
    }
    _ownerKey ??= key;
    _returnKey = key;
    return true;
  }

  private async Task HandleAsync(string action, string value)
  {
    if (_busy || _visible is null)
    {
      return;
    }

    switch (action)
    {
      case "back": await BackAsync(); break;
      case "radar": await ReturnRadarAsync(); break;
      case "history":
        await Navigation.PushAsync(new BookingsPage(historyBackdrop: _item.State == BookingState.Confirmed ?
          new BookingsPage.PassBackdrop(_item.VenueName, _item.Name, ServiceDateLabel(_item.ServiceDate), _item.PaidAmount, _item.Money?.VenueBalance) : null));
        break;
      case "check": case "retry": await CheckReturnAsync(); break;
      case "hosted" when Processing && HostedUrl() is { } url: await Browser.Default.OpenAsync(url, BrowserLaunchMode.External); break;
      case "recover-checkout": await ResumeCheckoutAsync(); break;
      case "pay" when !_denied:
        await PayAsync();
        break;
    }
  }

  private Uri? HostedUrl() => _item.PaymentMethod is not "PromptPay" && Uri.TryCreate(_item.CheckoutUrl, UriKind.Absolute, out var url) &&
    url.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(url.UserInfo) && _item.ExpiresAt > Now ? url : null;

  private async Task ResumeCheckoutAsync()
  {
    if (_busy || _item.PaymentState != "Processing" || _item.BookingName is not { } name ||
        _item.PolicyVersion is not int policy || _item.ExpiresAt <= Now)
    {
      return;
    }

    _busy = true;
    try
    {
      if (!await VerifyOwnerAsync())
      {
        return;
      }

      var result = await _api.CheckoutAsync(_item.Id, new BookingCheckoutInput(name, policy, true, _item.PaymentMethod ?? "Hosted", _item.PaymentEmail));
      if (!await VerifyOwnerAsync())
      {
        return;
      }

      if (result.Data is not { } item) { Status = NightUi.Error(result); return; }
      Update(item);
      if (Processing && HostedUrl() is { } url)
      {
        await Browser.Default.OpenAsync(url, BrowserLaunchMode.External);
      }
    }
    finally { _busy = false; }
  }

  private async Task PayAsync()
  {
    if (!_loaded || _busy || !Unstarted || Now >= _item.ExpiresAt || form.Payment(_item.PolicyVersion ?? 0) is not { } payment)
    {
      return;
    }

    _busy = true;
    try
    {
      if (!await VerifyOwnerAsync() || _returnKey is null)
      {
        return;
      }

      Preferences.Default.Set(_returnKey, _item.Id.ToString());
      _uncertain = true;
      Render();
      var result = await _api.CheckoutAsync(_item.Id, payment);
      if (!await VerifyOwnerAsync())
      {
        return;
      }

      if (result.Data is { } item)
      {
        Update(item);

      }
      else
      {
        Status = NightUi.Error(result);
        if (result.HttpStatus is 400 or 409 or 422)
        {
          _consent = false;
        }
      }
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { Status = T("NetworkError"); }
    finally
    {
      _busy = false;
      if (_visible is { } live)
      {
        _ = CheckAsync(live.Token);
      }

      Render();
    }
  }

  private async Task ReturnRadarAsync()
  {
    await Navigation.PopToRootAsync(false);
    await Shell.Current.GoToAsync("//radar");
  }

  protected override bool OnBackButtonPressed() { _ = BackAsync(); return true; }
  private async Task BackAsync()
  {
    if (_busy)
    {
      return;
    }

    _busy = true;
    try
    {
      if (_surface.CloseOverlay())
      {
        return;
      }

      if (!_denied && Unstarted && Now < _item.ExpiresAt && await VerifyOwnerAsync())
      {
        var release = await _api.ReleaseAsync(_item.Id);
        if (!release.Success)
        {
          Status = NightUi.Error(release);
          if (!await ConfirmLeavingHoldAsync()) { return; }
        }
      }
      await Navigation.PopAsync();
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
    {
      Status = T("NetworkError");
      if (await ConfirmLeavingHoldAsync()) { await Navigation.PopAsync(); }
    }
    finally { _busy = false; }
  }

  private Task<bool> ConfirmLeavingHoldAsync()
  {
    return DisplayAlertAsync(T("LeaveHoldTitle"), T("LeaveHoldMessage"), T("LeaveHold"), T("StayOnBooking"));
  }
}

internal static class CheckoutRecovery
{
  private static Guid? _returned;
  private static bool _restoring;

  internal static void ReceiveReturn(Guid id)
  {
    _returned = id;
    if (TryGetActiveShellPage(out var page))
    {
      page.Dispatcher.Dispatch(async () => await RestoreAsync(page));
    }
  }

  internal static async Task<string?> KeyAsync()
  {
    var token = await ServiceHelper.Get<IAuthStore>().GetTokenAsync();
    if (string.IsNullOrWhiteSpace(token))
    {
      return null;
    }

    var digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));
    return "cozy.checkout." + Convert.ToHexString(digest);
  }

  internal static async Task RestoreAsync(Page page)
  {
    if (_restoring)
    {
      return;
    }

    _restoring = true;
    try
    {
      if (await KeyAsync() is not { } key)
      {
        return;
      }

      var redirect = _returned;
      if (!Guid.TryParse(Preferences.Default.Get(key, ""), out var id) && redirect is null)
      {
        return;
      }

      if (redirect is Guid returned)
      {
        id = returned;
      }

      if (page is BookingDetailPage current && current.BookingId == id)
      {
        await current.CheckReturnAsync();
        ClearReturnedIfCurrent(redirect);
        return;
      }
      var lookup = await ServiceHelper.Get<ICozyApi>().GetBookingAsync(id);
      if (lookup.Data is { } item && TryGetActiveShellPage(out var currentPage) && currentPage == page)
      {
        await page.Navigation.PushAsync(new BookingDetailPage(item));
        ClearReturnedIfCurrent(redirect);
      }
      else if (lookup.HttpStatus == 404)
      {
        Preferences.Default.Remove(key);
        if (redirect is Guid returnedForNotFound && returnedForNotFound == id)
        {
          ClearReturnedIfCurrent(redirect);
        }
      }
    }
    catch (AuthStoreException)
    {
      await page.DisplayAlertAsync(AuthText.RetryTitle,
        AuthText.Get("auth.error.storage.failed"), AuthText.Back);
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { }
    finally { _restoring = false; }
  }

  private static void ClearReturnedIfCurrent(Guid? expected)
  {
    if (expected is Guid candidate && _returned == candidate)
    {
      _returned = null;
    }
  }

  private static bool TryGetActiveShellPage([NotNullWhen(true)] out Page? page)
  {
    page = Application.Current?.Windows.FirstOrDefault(window => window.Page is Shell)?.Page is Shell shell
      ? shell.CurrentPage
      : null;
    return page is not null;
  }
}
