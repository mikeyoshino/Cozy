namespace Cozy.Club.Web.Components.Pages.Bookings;

using Cozy.Contracts.Features.Bookings;

public partial class BookingTiersPanel
{
  private string? Gig, Name, Zone;
  private Guid? GigId;
  private BookingTierItem[] Tiers = [];
  private BookingTierItem? Selected;
  private DateTime From, To;
  private decimal Price;
  private int Capacity, Maximum;

  private Task ChooseGig(string? value) => RunAsync(async () =>
  {
    Gig = value;
    GigId = ParseGig(value);
    await LoadAsync();
  });

  protected override async Task LoadAsync()
  {
    Tiers = GigId == null ? [] : await Api.GetAsync<BookingTierItem[]>(Venue.Path($"gigs/{GigId}/ticket-types"));
    Reset();
  }

  private void Reset()
  {
    Selected = null;
    Name = Zone = "";
    Price = 0;
    Capacity = 100;
    Maximum = 4;
    From = Venue.Local(DateTimeOffset.UtcNow);
    To = From.AddDays(1);
  }

  private void Edit(BookingTierItem item)
  {
    Selected = item;
    var tier = item.Details;
    Name = tier.Name;
    Zone = tier.Zone;
    Price = tier.Price;
    Capacity = tier.Capacity;
    Maximum = tier.MaxPerBooking;
    From = Venue.Local(tier.SaleFrom);
    To = Venue.Local(tier.SaleUntil);
  }

  private Task Save() => RunAsync(async () =>
  {
    var path = $"gigs/{GigId}/ticket-types";
    var tier = new BookingTierInput(Name?.Trim() ?? "", Zone?.Trim() ?? "", Price, Capacity, Maximum,
      Venue.Instant(From), Venue.Instant(To), Selected?.Details.Version ?? 0);
    await Api.SendAsync<BookingTierItem>(Selected == null ? HttpMethod.Post : HttpMethod.Put,
      Venue.Path(Selected == null ? path : $"{path}/{Selected.Id}"), tier);
    await LoadAsync();
  }, L["BkSaved"]);
}
