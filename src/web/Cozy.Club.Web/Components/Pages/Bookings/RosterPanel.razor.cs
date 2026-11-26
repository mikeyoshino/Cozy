namespace Cozy.Club.Web.Components.Pages.Bookings;

using Cozy.Club.Web.Components.UI.Forms;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;

public partial class RosterPanel
{
  private DateOnly Night;
  private string? Query, State, Cursor;
  private string Filter = "";
  private BookingRosterPage Page = new([], null);
  private readonly Stack<string?> History = [];
  private StaffBookingDetails? Detail;
  private IReadOnlyList<CozySelectOption> States => [new("", L["BkAll"]), .. Enum.GetNames<BookingState>().Select(s => new CozySelectOption(s, L["Bk" + s]))];

  protected override async Task LoadAsync()
  {
    if (Night == default) { Night = DateOnly.FromDateTime(Venue.Local(DateTimeOffset.UtcNow).AddHours(-4)); }
    var filter = $"serviceDate={ServiceDateKey(Night)}&q={Uri.EscapeDataString(Query?.Trim() ?? "")}&status={Uri.EscapeDataString(State ?? "")}&limit=40";
    await Read(filter, null);
    Filter = filter;
    History.Clear();
    Detail = null;
  }
  private Task Search() => RunAsync(LoadAsync);
  private async Task Read(string filter, string? cursor)
  {
    var path = $"bookings?{filter}" + (cursor == null ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
    Page = await Api.GetAsync<BookingRosterPage>(Venue.Path(path));
    Cursor = cursor;
  }

  private Task Next() => RunAsync(async () =>
  {
    var old = Cursor;
    await Read(Filter, Page.NextCursor);
    History.Push(old);
    Detail = null;
  });
  private Task Previous() => RunAsync(async () =>
  {
    await Read(Filter, History.Peek());
    History.Pop();
    Detail = null;
  });
  private Task Open(Guid id) => RunAsync(async () => Detail = await Api.GetAsync<StaffBookingDetails>(Venue.Path($"bookings/{id}")));

  private Task Arrive() => RunAsync(async () =>
  {
    var row = Detail!.Booking;
    await Api.SendAsync<BookingArrivalResult>(HttpMethod.Post, Venue.Path($"bookings/{row.Id}/arrival"),
      new RecordBookingArrival(row.ServiceDate, Guid.NewGuid()));
    await Read(Filter, Cursor);
    Detail = await Api.GetAsync<StaffBookingDetails>(Venue.Path($"bookings/{row.Id}"));
  }, L["BkSaved"]);
}
