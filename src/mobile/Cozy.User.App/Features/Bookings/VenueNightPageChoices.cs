namespace Cozy.User.App.Features.Bookings;

using Cozy.Contracts.Features.Bookings;
using Cozy.Mobile.Core.Bookings;
using static NightUi;

internal sealed partial class VenueNightPage
{
  private async Task HandleAsync(string action, string value)
  {
    if (_acting || _live is null)
    {
      return;
    }

    switch (action)
    {
      case "back": await GoBackAsync(); break;
      case "book" when _draft.Date.HasValue: _choosing = true; Render(); break;
      case "saved":
        Preferences.Default.Set($"venue-saved-{_venue:N}", !Preferences.Default.Get($"venue-saved-{_venue:N}", false));
        Render();
        break;
      case "date" when !_choosing && DateOnly.TryParseExact(value, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
          System.Globalization.DateTimeStyles.None, out var date) && _days.ContainsKey(date):
        SelectNight(date); break;
      case "append" when !_choosing: await AppendAsync(); break;
      case "retry": Reload(); break;
      case "legacy": await Navigation.PushAsync(new BookingsPage(_venue, _name, _radarSession)); break;
      case "kind" when Enum.TryParse<BookingProductKind>(value, out var kind) && Enum.IsDefined(kind):
        _draft.SelectKind(kind); Render(); break;
      case "guests" when int.TryParse(value, out var delta) && Math.Abs((long)delta) == 1:
        if (_draft.ChangeParty(_draft.Party + delta))
        {
          Message(T("SelectionChanged"));
        }
        else
        {
          Render();
        }
        break;
      case "deal" when Guid.TryParse(value, out var deal) && _draft.Options?.Deals.Any(d => d.DealId == deal) == true:
        _draft.SelectDeal(deal); Render(); break;
      case "clear-deal": _draft.SelectDeal(Guid.Empty); Render(); break;
      case "table" when Guid.TryParse(value, out var table): _draft.SelectTable(table); Render(); break;
      case "arrival" when int.TryParse(value, out var index) && index >= 0 && index < _draft.Arrivals.Length:
        _draft.SelectArrival(_draft.Arrivals[index]); Render(); break;
      case "event" when Guid.TryParse(value, out var gig) && _draft.Options?.Events.Any(e => e.GigId == gig) == true:
        _draft.SelectEvent(gig); Render(); break;
      case "ticket":
        var line = value.Split(',');
        if (line.Length == 2 && Guid.TryParse(line[0], out var id) && int.TryParse(line[1], out var change) && change is -1 or 1)
        {
          _draft.SetQuantity(id, _draft.Quantities.GetValueOrDefault(id) + change);
          Render();
        }
        break;
      case "review": await ReserveAsync(); break;
      case "recover" when Guid.TryParse(value, out var key) && _pending.FirstOrDefault(p => p.Request.RequestKey == key) is { } pending:
        await ReserveAsync(pending); break;
    }
  }

  private string TableStatus(BookingTableOption table)
  {
    if (_draft.Table?.TableId == table.TableId)
    {
      return T("Selected");
    }

    if (table.Capacity > 0 && table.Capacity < _draft.Party)
    {
      return T("TooSmall");
    }

    if (_draft.CanSelect(table))
    {
      return T("Available");
    }

    if (_draft.Kind == BookingProductKind.Deal && (table.Eligible || table.Reason == "ProductDisabled"))
    {
      return T("NotEligible");
    }

    return T(table.Reason ?? "Unavailable");
  }
}
