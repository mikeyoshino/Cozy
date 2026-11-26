namespace Cozy.Club.Web.Components.Pages.Bookings;

using Cozy.Contracts.Features.Bookings;

public partial class BookingScanPanel
{
  private DateOnly Night;
  private string? Code;
  private BookingArrivalResult? Result;
  protected override Task LoadAsync()
  {
    Night = DateOnly.FromDateTime(Venue.Local(DateTimeOffset.UtcNow).AddHours(-4));
    return Task.CompletedTask;
  }
  private Task Scan() => RunAsync(async () =>
  {
    Result = null;
    Result = await Api.SendAsync<BookingArrivalResult>(HttpMethod.Post, Venue.Path("ticketing/check-in"),
      new ScanNightTicket(Code?.Trim() ?? "", Night, Guid.NewGuid()));
    Code = null;
  });
}
