namespace Cozy.Infrastructure.Features.Promotions;

using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Promotions;
using Cozy.Contracts.Features.Ticketing;
using Cozy.Contracts.Features.Ticketing.PurchaseTicket;

public sealed partial class CommerceService : IRegularTicketSales
{
  // A historical order can have a key but no booking. Always replay its own receipt.
  private async Task<Result<PurchaseTicketResponse>?> IssuedPurchase(PurchaseTicketCommand command, CancellationToken ct)
  {
    var previous = await ticketOrderRepository.Query().AsNoTracking().SingleOrDefaultAsync(o =>
      o.BuyerUserId == current.UserId && o.RequestKey == command.RequestKey, ct);
    if (previous == null)
    {
      return null;
    }
    if (previous.TicketTypeId != command.TicketTypeId || previous.Quantity != command.Quantity)
    {
      return ApiError.From(TicketingErrorCode.RequestKeyConflict);
    }
    if (previous.Status != TicketOrderStatus.Issued)
    {
      return ApiError.From(TicketingErrorCode.InvalidState);
    }
    var codes = await ticketRepository.Query().Where(t => t.TicketOrderId == previous.Id.Value && t.OwnerUserId == current.UserId)
      .OrderBy(t => t.Code).Select(t => t.Code).ToArrayAsync(ct);
    var bookingId = await promotionReservationRepository.Query().Where(r => r.Id == previous.Id.Value &&
      r.UserId == current.UserId && r.RequestKey == command.RequestKey).Select(r => (Guid?)r.Id).SingleOrDefaultAsync(ct);
    return new PurchaseTicketResponse(previous.Id.Value, previous.Total, codes, bookingId, BookingState.Confirmed);
  }

  public async Task<Result<PurchaseTicketResponse>> PurchaseTickets(PurchaseTicketCommand command, CancellationToken ct)
  {
    RequireCustomer();
    var requestKey = command.RequestKey ?? Guid.NewGuid();
    Guid? venue = null;
    if (command.RequestKey.HasValue)
    {
      if (await IssuedPurchase(command, ct) is { } receipt)
      {
        return receipt;
      }
      venue = await promotionReservationRepository.Query().Where(r => r.UserId == current.UserId && r.RequestKey == requestKey)
        .Select(r => (Guid?)r.VenueId).SingleOrDefaultAsync(ct);
    }
    if (venue == null)
    {
      var typeId = new TicketTypeId(command.TicketTypeId);
      var gig = await ticketTypeRepository.Query().Where(t => t.Id == typeId).Select(t => (Guid?)t.GigId).SingleOrDefaultAsync(ct);
      if (gig == null)
      {
        return ApiError.From(TicketingErrorCode.TicketTypeNotFound);
      }
      venue = await gigRepository.Query().Where(g => g.Id == new GigId(gig.Value)).Select(g => (Guid?)g.VenueId).SingleOrDefaultAsync(ct);
      if (venue == null)
      {
        return ApiError.From(TicketingErrorCode.SalesPaused);
      }
    }

    try
    {
      var booking = await Hold(new(venue.Value, null, null, requestKey, command.Quantity, command.TicketTypeId), ct);
      if (booking.State == BookingState.Held)
      {
        booking = await Checkout(booking.Id, ct);
      }
      return booking.State switch
      {
        BookingState.Held or BookingState.Confirmed => new PurchaseTicketResponse(booking.Id, booking.Price, booking.TicketCodes ?? [],
          booking.Id, booking.State, booking.CheckoutUrl),
        BookingState.Expired => ApiError.From(TicketingErrorCode.HoldExpired),
        BookingState.Failed => ApiError.From(TicketingErrorCode.PaymentFailed),
        BookingState.Reconciliation => ApiError.From(TicketingErrorCode.PaymentReview),
        _ => ApiError.From(TicketingErrorCode.InvalidState)
      };
    }
    catch (CommerceException e) when (e.Error.Status == 409 && e.Fields?.ContainsKey("quantity") == true)
    {
      return ApiError.From(TicketingErrorCode.SoldOut);
    }
    catch (CommerceException e) when (e.Error.Status == 409 && e.Fields?.ContainsKey("requestKey") == true)
    {
      return ApiError.From(TicketingErrorCode.RequestKeyConflict);
    }
    catch (CommerceException e) when (e.Error.Status == 409 && (e.Fields?.ContainsKey("ticketTypeId") == true || e.Fields?.ContainsKey("venueId") == true))
    {
      return ApiError.From(TicketingErrorCode.SalesPaused);
    }
    catch (CommerceException e) when (e.Error.Status == 503)
    {
      return ApiError.From(TicketingErrorCode.PaymentUnavailable);
    }
  }
}
