namespace Cozy.User.App.Features.Bookings;

using System.Net.Mail;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using static NightUi;
using static NightSurface;

internal sealed partial class BookingDetailPage
{
  private Label? holdClock;
  private CheckBox? agree;
  private bool passOpen;
  private bool renderedQr;
  private bool ShowPaymentQr => BookingCheckoutModel.CanDisplayPaymentQr(_item, Now, _loaded && !_denied);
  private bool CanViewPass => BookingCheckoutModel.CanDisplayAdmission(_item, Now, _loaded && !_denied);
  private Task Act(string name) => HandleAsync(name, "");
  private async Task TickClockAsync(CancellationToken ct)
  {
    try
    {
      while (!ct.IsCancellationRequested)
      {
        if (holdClock is not null)
        {
          var left = _item.ExpiresAt - Now;
          holdClock.Text = left <= TimeSpan.Zero ? T("Expired") : T("HoldClock", (int)left.TotalMinutes, left.Seconds);
        }
        if (passOpen && !CanViewPass) { _surface.CloseOverlay(); passOpen = false; }
        if (Unstarted)
        {
          UpdatePay();
        }

        if (renderedQr != ShowPaymentQr)
        {
          Render();
        }

        await Task.Delay(1000, ct);
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
  }

  private void Render()
  {
    renderedQr = ShowPaymentQr;
    var screen = _denied ? "unavailable" : !_loaded ? "loading" : Unstarted ? "review" : _item.State == BookingState.Confirmed ? "pass" : "payment";
    _surface.Begin(screen, T(screen == "review" ? "ReviewTitle" : "YourBooking"), BackAsync);
    if (!CanViewPass && passOpen) { _surface.CloseOverlay(); passOpen = false; }
    if (screen == "loading")
    {
      _surface.Row("loading", null, () => Label(T("Loading")));
    }

    if (screen == "review")
    {
      RenderReview();
    }

    if (screen == "payment")
    {
      RenderPayment();
    }

    if (screen == "pass")
    {
      RenderPass();
    }

    if (!string.IsNullOrEmpty(_status))
    {
      _surface.Row("status", _status, () => Label(_status, 14, true, Red));
    }

    if (screen == "unavailable" || screen == "loading" && !string.IsNullOrEmpty(_status))
    {
      _surface.Row("retry", null, () => Button(T("TryAgain"), CheckReturnAsync));
    }

    _surface.End();
  }
  private View Summary(bool pass)
  {
    var i = _item;
    var list = Stack(Label(i.VenueName ?? i.Name, 21, true), Label(i.Name, 14, false, Muted));
    void Add(string key, string? value)
    {
      if (!string.IsNullOrWhiteSpace(value))
      {
        list.Add(Pair(Label(T(key), 12, false, Muted), Label(value, 13, true)));
      }
    }
    if (pass) { Add("BookedFor", i.BookingName); Add("Reference", i.Reference ?? i.PaymentReference); }
    Add("ServiceNight", ServiceDateLabel(i.ServiceDate));
    if (i.ArrivalAt.HasValue)
    {
      Add("ArrivalTime", When(i.ArrivalAt.Value, i.TimeZoneId));
    }
    else if (i.FirstPerformanceAt.HasValue)
    {
      Add("FirstShow", When(i.FirstPerformanceAt.Value, i.TimeZoneId));
    }

    if (i.TableCode is not null)
    {
      Add("Choice", T("TableName", i.TableCode));
    }

    if (i.PartySize.HasValue)
    {
      Add("Guests", i.PartySize.Value.ToString());
    }

    if (i.ProductKind == BookingProductKind.Tickets)
    {
      Add("Tickets", i.Lines?.Sum(x => x.Quantity).ToString());
    }

    foreach (var line in i.Lines ?? [])
    {
      if (i.ProductKind == BookingProductKind.Tickets)
      {
        list.Add(Pair(Label(line.Name + " × " + line.Quantity), Label(Amount(line.UnitPrice * line.Quantity, i.Money?.Currency ?? "THB"))));
      }

      foreach (var inclusion in line.Inclusions)
      {
        list.Add(Label("• " + inclusion, 13, false, Muted));
      }
    }
    if (pass)
    {
      Add("Paid", Amount(i.PaidAmount, i.Money?.Currency ?? "THB"));
      if (i.Money is { } m && i.ProductKind != BookingProductKind.Tickets)
      {
        Add("VenueBalance", Amount(m.VenueBalance, m.Currency));
      }
    }
    else if (i.Money is { } money)
    {
      list.Add(Money(money)); list.Add(Label(T(i.ProductKind == BookingProductKind.Tickets ? "AdmissionOnly" :
        money.Basis == BookingPriceBasis.FixedPackage ? "PackageHelp" : "MinimumHelp"), 12, false, Muted));
    }
    return Card(list);
  }
  private void ReviewRow(string key, Func<View> make) => _surface.Row(key, _item.Id, make);
  private void RenderReview()
  {
    ReviewRow("intro", () => Stack(Label(T("LastLook"), 27, true), Label(T("NightTogether"), 13, false, Muted),
      Label("① " + T("Choose") + "     ● " + T("ReviewStep") + "     ③ " + T("Confirm"), 12, true)));
    _surface.Row("summary", _item, () => Summary(false));
    ReviewRow("name", () =>
    {
      var name = new Entry { Text = _name, Placeholder = T("NameExample"), MaxLength = 60, TextColor = Colors.White };
      name.TextChanged += (_, e) => { _name = e.NewTextValue ?? ""; UpdatePay(); };
      return Stack(Label(T("BookingName"), 14, true), name, Label(T("NameHelp"), 12, false, Muted));
    });
    ReviewRow("email", () =>
    {
      var email = new Entry { Text = _email, Placeholder = "name@example.com", Keyboard = Keyboard.Email, MaxLength = 254, TextColor = Colors.White };
      email.TextChanged += (_, e) => { _email = e.NewTextValue ?? ""; UpdatePay(); };
      return Stack(Label(T("PaymentEmail"), 14, true), email);
    });
    _surface.Row("terms", _item.Terms, () => Card(Label(_item.Terms, 13)));
    ReviewRow("agree", () =>
    {
      agree = new CheckBox { IsChecked = _consent, Color = Red };
      agree.CheckedChanged += (_, e) => { _consent = e.Value; UpdatePay(); };
      var grid = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
      grid.Add(agree); grid.Add(Label(T("Consent")), 1); return grid;
    });
    agree!.IsChecked = _consent;
    ReviewRow("policy", () => Button(T("ViewPolicy"), () => { _surface.Overlay(T("ViewPolicy"), Label(_item.Terms)); return Task.CompletedTask; }));
    ReviewRow("clock", () => holdClock = Label("", 12, false, Muted));
    UpdatePay();
  }
  private void UpdatePay()
  {
    if (!Unstarted || _denied || !_loaded)
    {
      return;
    }

    _surface.Sticky(T("PayNow") + "\n" + Amount(_item.Price, _item.Money?.Currency ?? "THB"), T("PayAction"), PayAsync,
      _loaded && !_busy && _item.ExpiresAt > Now && form.CanPay);
  }

  private void RenderPayment()
  {
    var state = Processing ? T("CheckingPayment") : T(_item.State.ToString());
    _surface.Row("title", state, () => Label(state, 25, true)); _surface.Row("summary", _item, () => Summary(false));
    var reference = _item.Reference ?? _item.PaymentReference;
    _surface.Row("reference", reference, () => Label(T("Reference") + " · " + reference));
    if (Processing || _item.State == BookingState.Reconciliation)
    {
      _surface.Row("support", reference, () => Label(T("Support", reference), 12, false, Muted));
    }

    if (_item.StatusReason is { } reason)
    {
      _surface.Row("reason", reason, () => Label(reason));
    }

    if (ShowPaymentQr)
    {
      _surface.Row("paymentqr", _item.PaymentQrData, () =>
      {
        var actions = new HorizontalStackLayout { Spacing = 8, Children = { Button(T("SaveQr"), () => ExportQr(false)), Button(T("ShareQr"), () => ExportQr(true)) } };
        return Card(Stack(Label("PromptPay", 20, true), BookingsPage.CodeImage(_item.PaymentQrData!, "PromptPay"), Label(T("ScanQr"), 13, false, Muted), actions));
      });
      _surface.Row("clock", null, () => holdClock = Label("", 12, false, Muted));
    }
    if (Processing && HostedUrl() is not null)
    {
      _surface.Row("hosted", null, () => Button(T("OpenCheckout"), () => Act("hosted")));
    }

    if (!ShowPaymentQr && Processing && _item.PaymentState == "Processing" && _item.BookingName is not null && _item.PolicyVersion.HasValue && _item.ExpiresAt > Now)
    {
      _surface.Row("resume", null, () => Button(T("ResumeCheckout"), ResumeCheckoutAsync));
    }

    _surface.Row("check", null, () => Button(T("CheckStatus"), CheckReturnAsync));
    _surface.Row("radar", null, () => Button(T("BackRadar"), ReturnRadarAsync));
    _surface.Sticky("", T("MyBookings"), () => Act("history"));
  }

  private async Task ExportQr(bool share)
  {
    if (!ShowPaymentQr || !await VerifyOwnerAsync() || !ShowPaymentQr)
    {
      return;
    }

    var bytes = BookingsPage.CodeBytes(_item.PaymentQrData!);
    var fileName = $"Cozy-PromptPay-{_item.Id:N}.png";
#if ANDROID
    if (!share && OperatingSystem.IsAndroidVersionAtLeast(29))
    {
      var resolver = Android.App.Application.Context.ContentResolver!;
      using var values = new Android.Content.ContentValues();
      values.Put("_display_name", fileName); values.Put("mime_type", "image/png");
      values.Put("relative_path", Android.OS.Environment.DirectoryPictures + "/Cozy"); values.Put("is_pending", 1);
      var uri = resolver.Insert(Android.Provider.MediaStore.Images.Media.ExternalContentUri!, values) ?? throw new IOException();
      try
      {
        using (var output = resolver.OpenOutputStream(uri) ?? throw new IOException()) { await output.WriteAsync(bytes); }
        values.Clear(); values.Put("is_pending", 0); resolver.Update(uri, values, null, null);
      }
      catch { resolver.Delete(uri, null, null); throw; }
      await DisplayAlertAsync("PromptPay", T("QrSaved"), T("Close")); return;
    }
#endif
    var path = Path.Combine(FileSystem.CacheDirectory, fileName);
    await File.WriteAllBytesAsync(path, bytes);
    await Share.Default.RequestAsync(new ShareFileRequest(share ? T("ShareQr") : T("SaveQr"), new ShareFile(path, "image/png")));
  }
  private void RenderPass()
  {
    _surface.Row("success", null, () => Stack(Label("✓", 46, true, Red), Label(T("AllSet"), 11, true, Red), Label(T("GoodNight"), 28, true), Label(T("Confirmed"))));
    _surface.Row("summary", _item, () => Summary(true));
    if (CanViewPass && Codes().Any())
    {
      _surface.Row("codes", null, () => Button(T("ShowQR"), () =>
      {
        if (!CanViewPass)
        {
          return Task.CompletedTask;
        }

        var qr = Stack(); var n = 0;
        foreach (var code in Codes())
        {
          var label = _item.ProductKind == BookingProductKind.Tickets ? T("AdmissionNumber", ++n) : T("GroupPass");
          qr.Add(Label(label, 16, true)); qr.Add(BookingsPage.CodeImage(code, label)); qr.Add(Label(code, 12));
        }
        passOpen = true; _surface.Overlay(T("ShowQR"), qr); return Task.CompletedTask;
      }));
    }
    else if (_item.EntitlementStatus is { } status)
    {
      _surface.Row("entitlement", status, () => Label(T(status)));
    }

    _surface.Row("history", null, () => Button(T("MyBookings"), () => Act("history"), selected: true));
    _surface.Row("radar", null, () => Button(T("BackRadar"), ReturnRadarAsync));
  }
  private IEnumerable<string> Codes() => (_item.ProductKind == BookingProductKind.Tickets || _item.TicketCodes?.Count > 0) ? _item.TicketCodes ?? [] :
    _item.BenefitCode is { Length: > 0 } code ? [code] : [];
}
