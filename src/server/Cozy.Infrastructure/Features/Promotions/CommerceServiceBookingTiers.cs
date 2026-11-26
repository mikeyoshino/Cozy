namespace Cozy.Infrastructure.Features.Promotions;

using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Infrastructure.Features.Venues;

public sealed partial class CommerceService
{
  private async Task ValidateBookingDeal(Guid venue, PromotionInput input, CancellationToken ct)
  {
    if (input.Basis == null)
    {
      Check(input.BasisAmount == null && input.Deposit == null && input.EligibleTableIds == null &&
        input.MaxPartySize == null && input.ArrivalBy == null && input.Inclusions == null, "basis", "Select a booking price basis for package terms.");
      return;
    }
    Check(input.Basis is BookingPriceBasis.MinimumSpend or BookingPriceBasis.FixedPackage && input.TicketTypeId == null &&
      input.BasisAmount is decimal amount && ValidAmount(amount) && input.Deposit is decimal deposit &&
      ValidAmount(deposit) && deposit <= amount, "deposit", "Provide a valid minimum or package price and credited deposit.");
    Check(input.MaxPartySize is null or (> 0 and <= 100) && (input.Inclusions == null || input.Inclusions.Length <= 30 &&
      input.Inclusions.All(s => FloorPlanDetails.ValidName(s, 200))), "inclusions", "Provide valid package inclusions and a party limit.");
    if (input.EligibleTableIds is { } ids)
    {
      Check(ids.Length is > 0 and <= FloorPlanDetails.ObjectLimit && ids.Distinct().Count() == ids.Length &&
        await Catalog<VenuePhysicalTable>().Query().CountAsync(t => t.VenueId == venue && !t.Retired && ids.Contains(t.Id), ct) == ids.Length,
        "eligibleTableIds", "Select physical tables from this venue.");
    }
  }

  private static BookingTierItem TierDetails(TicketType tier, Gig gig)
    => new(tier.Id.Value, new(tier.Name, tier.Zone ?? "", tier.Price, tier.Capacity, tier.MaxPerBooking ?? Math.Min(10, tier.Capacity),
      tier.SaleFrom ?? gig.CreatedAt, tier.SaleUntil ?? gig.EndsAtUtc, tier.BookingVersion), tier.Sold);

  public async Task<BookingTierItem[]> BookingTiers(Guid venue, Guid gigId, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.InventoryManage);
    var gig = Found(await gigRepository.FindAsync(g => g.VenueId == venue && g.Id == new GigId(gigId), ct));
    var tiers = await ticketTypeRepository.Query().AsNoTracking().Where(t => t.GigId == gigId).OrderBy(t => t.Name).ToArrayAsync(ct);
    return tiers.Select(t => TierDetails(t, gig)).ToArray();
  }

  public Task<BookingTierItem> SaveBookingTier(Guid venue, Guid gigId, Guid? id, BookingTierInput input, CancellationToken ct)
    => Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.InventoryManage);
      var gig = Found(await gigRepository.FindAsync(g => g.VenueId == venue && g.Id == new GigId(gigId), ct));
      Check(FloorPlanDetails.ValidName(input.Name, 120) && FloorPlanDetails.ValidName(input.Zone, 100), "name", "Provide a tier name and zone.");
      Check(ValidAmount(input.Price) && input.Price <= 100000 && input.Capacity is > 0 and <= 1000000 &&
        input.MaxPerBooking is >= 1 and <= 100 && input.MaxPerBooking <= input.Capacity, "capacity", "Choose valid pricing, stock and a purchase limit.");
      Check(input.SaleFrom < input.SaleUntil && input.SaleUntil <= gig.EndsAtUtc, "saleUntil", "The sales window must end by the end of the performance.");
      TicketType tier;
      BookingTierItem? before = null;
      if (id.HasValue)
      {
        var match = Found(await ticketTypeRepository.FindAsync(t => t.Id == new TicketTypeId(id.Value) && t.GigId == gigId, ct));
        tier = await LockTickets(match.Id.Value, ct);
        MatchVersion(tier.BookingVersion, input.Version);
        Check(input.Capacity >= tier.Sold, "capacity", "Capacity cannot fall below the allocated quantity.", 409);
        before = TierDetails(tier, gig);
        tier.ConfigureBooking(input.Name, input.Zone, input.Price, input.Capacity, input.MaxPerBooking, input.SaleFrom, input.SaleUntil);
      }
      else
      {
        MatchVersion(0, input.Version);
        tier = TicketType.CreateBookingTier(gigId, input.Name, input.Zone, input.Price, input.Capacity, input.MaxPerBooking, input.SaleFrom, input.SaleUntil);
        ticketTypeRepository.Add(tier);
      }
      var result = TierDetails(tier, gig);
      Audit(venue, "ticket.tier", tier.Id.Value, before, result);
      return result;
    }, ct);
}
