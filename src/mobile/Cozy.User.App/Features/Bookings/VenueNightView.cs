namespace Cozy.User.App.Features.Bookings;

using Cozy.Contracts.Features.Bookings;
using Cozy.Mobile.Core.Bookings;
using static NightUi;
using static NightSurface;

internal sealed partial class VenueNightPage
{
  private NightFloor? floor;
  private bool tableListOpen;
  private Button? lessParty, moreParty;
  private Label? partyNumber;
  private Task Act(string name, object? value = null) => HandleAsync(name, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "");

  private void TextRow(string id, string? text, int size = 14, bool bold = false)
  {
    if (!string.IsNullOrWhiteSpace(text))
    {
      _surface.Row(id, text, () => Label(text, size, bold));
    }
  }

  private void Render()
  {
    var o = _draft.Options;
    var day = _draft.Date.HasValue ? _days.GetValueOrDefault(_draft.Date.Value) : null;
    _surface.Begin(_choosing ? "choices" : "venue", _choosing ? T("BookNight") : "", GoBackAsync,
      _choosing ? _name + " · " + ServiceDateLabel(_draft.Date) : null);
    if (!_choosing)
    {
      RenderVenue(day);
    }
    else
    {
      TextRow("steps", "●  " + T("Choose") + "     ②  " + T("ReviewStep") + "     ③  " + T("Confirm"), 13, true);
      if (_draft.Kind != BookingProductKind.Tickets)
      {
        _surface.Row("party", null, () =>
        {
          lessParty = Button("−", () => Act("guests", -1)); moreParty = Button("+", () => Act("guests", 1));
          partyNumber = Label("", 17, true);
          var controls = new HorizontalStackLayout { Spacing = 10, Children = { lessParty, partyNumber, moreParty } };
          return Card(Pair(Stack(Label(T("Party"), 16, true), Label(T("ForTables"), 11, false, Muted)), controls));
        });
        partyNumber!.Text = _draft.Party.ToString(); lessParty!.IsEnabled = _draft.Party > 1;
        moreParty!.IsEnabled = _draft.Party < (o?.PartyLimit ?? _draft.Party);
      }
      _surface.Row("tabs", (_draft.Kind, o?.Deals.Length), () =>
      {
        var grid = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 3 };
        var i = 0;
        foreach (var kind in new[] { BookingProductKind.Table, BookingProductKind.Tickets, BookingProductKind.Deal })
        {
          grid.Add(Button(T(kind.ToString()) + (kind == BookingProductKind.Deal && o?.Deals.Length > 0 ? " " + o.Deals.Length : ""),
            () => Act("kind", kind), selected: _draft.Kind == kind), i++);
        }

        return grid;
      });
    }
    TextRow("notice", _notice);
    if ((_optionsError ?? (!_choosing ? _scheduleError : null)) is { } error)
    {
      TextRow("error", error); _surface.Row("retry", null, () => Button(T("TryAgain"), () => Act("retry")));
    }
    var state = o?.State ?? day?.State;
    if (state is not null && state != BookingDayState.Open)
    {
      TextRow("state", state == BookingDayState.Upcoming && (o?.NextSaleAt ?? day?.NextSaleAt) is { } at ? T("OpensAt", When(at, o?.TimeZoneId)) : T(state.Value.ToString()));
    }

    if (_choosing)
    {
      if (o is null && _optionsError is null)
      {
        TextRow("loading", T("Loading"));
      }

      if (o is not null)
      {
        switch (_draft.Kind)
        {
          case BookingProductKind.Tickets: RenderTickets(o); break;
          case BookingProductKind.Deal when _draft.Deal is null: RenderDeals(o); break;
          default: RenderFloor(o); break;
        }
      }
      foreach (var p in _pending.Where(p => p.Request.ServiceDate.HasValue))
      {
        _surface.Row("hold" + p.Request.RequestKey, p.ProductName, () => Button(T("ResumeHold", p.ProductName), () => Act("recover", p.Request.RequestKey)));
      }

      var m = _draft.Money;
      _surface.Sticky(m is null ? T(_draft.Kind == BookingProductKind.Tickets ? "ChooseTickets" : _draft.Kind == BookingProductKind.Deal ? "ChooseDealTable" : "ChooseTable") :
        T("PayNow") + "  " + Amount(m.PayNow, m.Currency), T("Review") + " →", () => Act("review"), _draft.CanReview && _optionsError is null && !_acting);
    }
    _surface.End();
  }

  private void RenderVenue(BookingCalendarDay? day)
  {
    var saved = Preferences.Default.Get($"venue-saved-{_venue:N}", false);
    _surface.Row("hero", (_profile?.CoverImageUrl, saved), () =>
    {
      var hasCover = Uri.TryCreate(_profile?.CoverImageUrl, UriKind.Absolute, out var cover) && cover.Scheme is "http" or "https";
      var image = new Image
      {
        Aspect = Aspect.AspectFill,
        Source = hasCover ? ImageSource.FromUri(cover!) :
        ImageSource.FromStream(_ => FileSystem.OpenAppPackageFileAsync("booking/venue-art.png"))
      };
      var grid = new Grid { HeightRequest = 205, Margin = new Thickness(-18, -12, -18, 0) };
      if (hasCover) { grid.Add(image); }
      else
      {
        var crop = new AbsoluteLayout { IsClippedToBounds = true };
        crop.Add(image);
        crop.SizeChanged += (_, _) =>
        {
          var height = 205d * 8;
          var width = height * 910 / 1729;
          AbsoluteLayout.SetLayoutBounds(image, new Rect((crop.Width - width) / 2, (205 - height) * 0.613, width, height));
        };
        grid.Add(crop);
      }
      grid.Add(new BoxView
      {
        InputTransparent = true,
        Background = new LinearGradientBrush(new GradientStopCollection {
        new(Colors.Transparent, 0.1f), new(Color.FromArgb("#33111112"), 0.4f), new(Color.FromArgb("#111112"), 1) }, new Point(0, 0), new Point(0, 1))
      });
      var back = Button("\uE5C4", GoBackAsync); var bookmark = Button(saved ? "\uE866" : "\uE867", () => Act("saved"));
      foreach (var button in new[] { back, bookmark })
      {
        button.FontFamily = "MaterialIcons"; button.FontSize = 21; button.WidthRequest = 38; button.HeightRequest = 38;
        button.CornerRadius = 19; button.Padding = 0; button.BackgroundColor = Color.FromArgb("#A6111112");
        button.VerticalOptions = LayoutOptions.Start;
      }
      back.HorizontalOptions = LayoutOptions.Start; bookmark.HorizontalOptions = LayoutOptions.End;
      back.Margin = new Thickness(18, 14); bookmark.Margin = new Thickness(18, 14);
      SemanticProperties.SetDescription(back, T("Back")); SemanticProperties.SetDescription(bookmark, T("SaveVenue"));
      grid.Add(back); grid.Add(bookmark); return grid;
    });
    TextRow("name", _name, 28, true); TextRow("address", _profile?.AddressLine);
    TextRow("tags", string.Join("   ·   ", new[] { _gigs.Length > 0 ? T("LiveMusic") : null, _profile?.VenueType, _profile?.DisplayHours }.Where(x => !string.IsNullOrEmpty(x))), 12);
    var count = _gigs.Sum(g => Math.Max(1, g.Artists.Count)); TextRow("lineup", T("Lineup") + "   " + T("ActCount", count), 19, true);
    _surface.Row("dates", (string.Join(',', _days.Values.Select(d => d.ServiceDate + ":" + d.State)), _draft.Date, _next), () =>
    {
      var dates = new HorizontalStackLayout { Spacing = 6 }; var first = _days.Keys.FirstOrDefault();
      foreach (var d in _days.Values)
      {
        var date = d.ServiceDate;
        var label = date == first ? T("Tonight") : date == first.AddDays(1) ? T("Tomorrow") : date.ToString("dddd");
        var chosen = date == _draft.Date;
        var button = new Border
        {
          MinimumWidthRequest = 83,
          Padding = new Thickness(13, 10),
          StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
          Stroke = chosen ? Red : Color.FromArgb("#16FFFFFF"),
          BackgroundColor = Color.FromArgb(chosen ? "#3B1A1E" : "#18181B"),
          Content = Stack(Label(label, 10, false, chosen ? Color.FromArgb("#FFA7AB") : Muted), Label(date.ToString("d MMM"), 15, true))
        };
        var choose = new TapGestureRecognizer(); choose.Tapped += async (_, _) => await Run(() => Act("date", date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        button.GestureRecognizers.Add(choose);
        SemanticProperties.SetDescription(button, label + " " + date.ToString("d MMM") + " " + T(d.State.ToString())); dates.Add(button);
      }
      if (_next.HasValue)
      {
        dates.Add(Button(T("MoreDates"), () => Act("append")));
      }

      return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = dates };
    });
    if (count > 0)
    {
      var i = 0;
      foreach (var g in _gigs)
      {
        var names = g.Artists.Count == 0 ? [g.Title] : g.Artists.Select(a => a.Name).ToArray();
        for (var n = 0; n < names.Length; n++)
        {
          var name = names[n]; var image = g.Artists.ElementAtOrDefault(n)?.ImageUrl;
          var start = g.Date.AddDays(g.StartsNextDay ? 1 : 0).ToDateTime(g.StartsAt); var end = g.Date.AddDays(g.EndsNextDay ? 1 : 0).ToDateTime(g.EndsAt);
          var time = start.ToString(g.StartsNextDay ? "ddd d MMM HH:mm" : "HH:mm") + "\n" + T("Duration", Math.Max(0, (int)(end - start).TotalMinutes)) + (g.EndsNextDay ? " · " + end.ToString("ddd d MMM HH:mm") : "");
          var info = g.Status == "Cancelled" ? T("Cancelled") + " " + g.CustomerMessage : string.Join(" · ", new[] { g.Title, g.StageName }.Where(x => x is not null).Distinct());
          _surface.Row("artist" + i++, (name, info, time, image), () =>
          {
            var row = new Grid { ColumnDefinitions = { new(new GridLength(46)), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 9 };
            row.Add(Uri.TryCreate(image, UriKind.Absolute, out var url) ? new Image { Source = url, Aspect = Aspect.AspectFill, HeightRequest = 46 } : Label(string.Concat(name.Take(2)), 18, true));
            row.Add(Stack(Label(name, 15, true), Label(info, 12, false, Muted)), 1); row.Add(Label(time, 11), 2); return row;
          });
        }
      }
    }
    else
    {
      TextRow("quiet", T(_draft.Options is null ? "Loading" : "QuietNight"));
    }

    _surface.Row("legacy", null, () => Button(T("VenueOffers"), () => Act("legacy")));
    var price = day?.StartingPrice;
    _surface.Sticky(T(price?.Kind == BookingProductKind.Tickets ? "AdmissionFromLabel" : "DepositFromLabel") + "\n" +
      (price is null ? "—" : Amount(price.Amount, price.Currency)), T("BookNight"), () => Act("book"), day is not null);
  }

  private void RenderTickets(BookingOptions o)
  {
    foreach (var gig in o.Events)
    {
      _surface.Row("event" + gig.GigId, (gig.Title, gig.StartsAt, _draft.Event?.GigId), () => Button(gig.Title + " · " + When(gig.StartsAt, o.TimeZoneId), () => Act("event", gig.GigId), selected: gig.GigId == _draft.Event?.GigId));
    }

    if (_draft.Event?.Tiers is not { Length: > 0 } tiers) { TextRow("empty", T("NoTickets")); return; }
    foreach (var tier in tiers)
    {
      var quantity = _draft.Quantities.GetValueOrDefault(tier.TicketTypeId);
      var max = o.State == BookingDayState.Open ? NightSelection.Limit(tier) : 0;
      _surface.Row("tier" + tier.TicketTypeId, (tier, max, quantity), () =>
      {
        var controls = new HorizontalStackLayout
        {
          Spacing = 6,
          Children = {
          Button("−", () => Act("ticket", tier.TicketTypeId + ",-1"), quantity > 0), Label(quantity.ToString(), 15, true),
          Button("+", () => Act("ticket", tier.TicketTypeId + ",1"), quantity < max) }
        };
        return Card(Stack(Label(tier.Name, 17, true), Label(tier.Zone), Pair(Label(Amount(tier.UnitPrice)), controls),
          Label(T("TicketsLeft", tier.CapacityRemaining, tier.MaxPerBooking) + (tier.Reason is null ? "" : " · " + T(tier.Reason)), 12, false, Muted)));
      });
    }
  }

  private void RenderDeals(BookingOptions o)
  {
    if (o.Deals.Length == 0)
    {
      TextRow("empty", T("NoDeals"));
    }

    foreach (var d in o.Deals)
    {
      var can = d.Sessions.Length > 0 && d.Remaining != 0 && !(d.MaxPartySize < _draft.Party);
      _surface.Row("deal" + d.DealId, (d, can), () =>
      {
        var card = Stack(Label(d.Name, 19, true), Label(d.Terms), Label(string.Join(" · ", d.Inclusions)));
        if (d.Sessions.MinBy(s => s.Money.PayNow)?.Money is { } m)
        {
          card.Add(Money(m));
        }

        card.Add(Label(When(d.SaleFrom, o.TimeZoneId) + " – " + When(d.SaleUntil, o.TimeZoneId), 12, false, Muted));
        card.Add(Label(T("DealWindow", When(d.UseFrom, o.TimeZoneId), When(d.UseUntil, o.TimeZoneId)), 12));
        if (d.Remaining.HasValue)
        {
          card.Add(Label(T("Remaining", d.Remaining.Value), 12));
        }

        if (d.MaxPartySize.HasValue)
        {
          card.Add(Label(T("GuestsMax", d.MaxPartySize.Value), 12));
        }

        if (d.Reason is not null)
        {
          card.Add(Label(T(d.Reason)));
        }

        if (d.NextSaleAt.HasValue)
        {
          card.Add(Label(T("OpensAt", When(d.NextSaleAt.Value, o.TimeZoneId))));
        }

        card.Add(Button(T("SelectDeal"), () => Act("deal", d.DealId), can, true)); return Card(card);
      });
    }
  }

  private void RenderFloor(BookingOptions o)
  {
    if (_draft.Deal is { } deal)
    {
      _surface.Row("selecteddeal", deal, () => Pair(Label(deal.Name, 17, true), Button(T("Change"), () => Act("clear-deal"))));
      var last = deal.Sessions.SelectMany(s => s.ArrivalInstants).Select(t => (DateTimeOffset?)t).Max();
      TextRow("includes", string.Join(" · ", deal.Inclusions) + (last.HasValue ? " · " + T("ArriveBy", When(last.Value, o.TimeZoneId)) : ""));
    }
    if (o.FloorObjects.Length == 0)
    {
      TextRow("nofloor", T("NoFloor"));
    }
    else
    {
      _surface.Row("floor", null, () => floor = new NightFloor(id => Act("table", id)));
      floor!.Apply(o, _draft, TableStatus);
      TextRow("legend", "● " + T("Available") + "    ● " + T("Selected") + "    ● " + T("Unavailable"), 11);
    }
    if (_draft.Table is { } t)
    {
      TextRow("selected", T("TableName", t.Code) + "   " + T("GuestsMax", t.Capacity), 18, true);
      TextRow("zone", _draft.Deal?.Name ?? t.Zone);
      if (_draft.Money is { } money) { _surface.Row("money", money, () => Card(Money(money, false))); TextRow("help", T(money.Basis == BookingPriceBasis.FixedPackage ? "PackageHelp" : "MinimumHelp"), 12); }
      var instants = _draft.Arrivals.ToArray();
      _surface.Row("arrivals", (string.Join(',', instants), _draft.Arrival), () =>
      {
        var picker = new Picker { Title = T("ArrivalTime"), TextColor = Colors.White, ItemsSource = instants.Select(a => When(a, o.TimeZoneId)).ToList() };
        picker.SelectedIndex = Array.FindIndex(instants, a => a == _draft.Arrival);
        picker.SelectedIndexChanged += async (_, _) => { if (picker.SelectedIndex >= 0) { await Act("arrival", picker.SelectedIndex); } };
        return Stack(Label(T("ArrivalTime"), 12), picker);
      });
    }
    else
    {
      TextRow("tap", T("TapTable"));
    }

    _surface.Row("tables", null, () => Button(T("TableList"), () => { tableListOpen = !tableListOpen; Render(); return Task.CompletedTask; }));
    if (tableListOpen)
    {
      foreach (var table in o.Tables)
      {
        var eligible = _draft.CanSelect(table); var status = TableStatus(table);
        _surface.Row("table" + table.TableId, (table.Code, table.Zone, table.Capacity, status, eligible), () =>
          Button(table.Code + " · " + table.Zone + " · " + T("Seats", table.Capacity) + " · " + status, () => Act("table", table.TableId), eligible));
      }
    }
  }
}
