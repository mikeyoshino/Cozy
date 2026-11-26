namespace Cozy.User.App.Features.Bookings;

using Cozy.Contracts.Features.Promotions;
using static NightUi;
using static NightSurface;

public partial class BookingsPage
{
  internal sealed record PassBackdrop(string? Venue, string Title, string? Date, decimal Paid, decimal? Balance);

  private void RenderHistory(string mode, string status, IEnumerable<HistoryRow> history)
  {
    var surface = _historyDocument!;
    var rows = history.ToArray();
    surface.Begin("history", T("HistoryTitle"), BackAsync);
    var backdrop = _historyBackdrop as PassBackdrop;
    surface.HistoryBackdrop(mode is "online" or "offline" ? backdrop?.Venue : null,
      mode is "online" or "offline" && backdrop is not null ? string.Join("   ·   ", backdrop.Title, backdrop.Date, Amount(backdrop.Paid), backdrop.Balance.HasValue ? Amount(backdrop.Balance.Value) : null) : null, BackAsync);
    if (!string.IsNullOrWhiteSpace(status))
    {
      surface.Row("status", status, () => Label(status));
    }

    if (mode == "signedOut")
    {
      surface.Row("login", null, () => Button(T("SignIn"), () => HistoryActionAsync("login", ""), selected: true));
    }

    if (mode == "online")
    {
      var info = T(rows.Length > 0 ? "HistoryIntro" : "HistoryEmpty");
      surface.Row("intro", info, () => Label(info, 13, false, Muted));
      foreach (var notice in _notices.Values)
      {
        surface.Row("alert" + notice.Id, notice, () =>
        {
          var card = Stack(Label(T(notice.Kind == "CancellationReview" ? "PerformanceCancelled" : "ScheduleChanged"), 15, true), Label(notice.DeliveredAt.ToLocalTime().ToString("g"), 12));
          if (!notice.ReadAt.HasValue)
          {
            card.Add(Button(T("MarkRead"), () => HistoryActionAsync("read", notice.Id.ToString())));
          }

          return NightSurface.Card(card);
        });
      }
    }
    foreach (var r in rows)
    {
      surface.Row("booking" + r.Id, (r, mode), () =>
      {
        var card = Stack(Label(T(r.State.ToString()), 11, true, Red), Label(r.Name, 17, true));
        var info = string.Join(" · ", new[] { ServiceDateLabel(r.ServiceDate), r.TableCode is null ? null : T("TableName", r.TableCode),
          r.Guests is null ? null : T("GuestCount", r.Guests), r.Tickets is null ? null : T("Tickets") + " × " + r.Tickets }.Where(x => !string.IsNullOrEmpty(x)));
        if (info.Length > 0)
        {
          card.Add(Label(info, 13, false, Muted));
        }

        if (r.Title is not null && r.Title != r.Name)
        {
          card.Add(Label(r.Title));
        }

        if (r.Amount.HasValue)
        {
          card.Add(Label(Amount(r.Amount.Value, r.Currency ?? "THB")));
        }

        if (mode == "offline" && r.Reference is not null)
        {
          card.Add(Label(T("Reference") + " · " + r.Reference));
        }

        if (mode == "online")
        {
          card.Add(Button(T(r.State == BookingState.Confirmed ? "ViewPass" : "ViewBooking") + " →", () => HistoryActionAsync("open", r.Id.ToString())));
        }

        return NightSurface.Card(card);
      });
    }

    if (mode == "offline")
    {
      surface.Row("retry", null, () => Button(T("TryAgain"), () => HistoryActionAsync("retry", ""), selected: true));
    }

    if (mode == "online" && rows.Length == 0)
    {
      surface.Row("radar", null, () => Button(T("BrowseRadar"), () => HistoryActionAsync("radar", ""), selected: true));
    }

    surface.End();
  }
}
