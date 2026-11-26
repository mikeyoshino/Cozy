namespace Cozy.Api.Features.Bookings;

using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Promotions;
using Cozy.Infrastructure.Features.Promotions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

[ApiController]
[Route("api/v1")]
public sealed class BookingsController(CommerceService service) : ControllerBase
{
  [HttpGet("venues/{venueId:guid}/offers")]
  [EndpointName("PublicVenueOffers")]
  public async Task<ApiResponse<IReadOnlyList<PublicOffer>>> Offers(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<IReadOnlyList<PublicOffer>>.Ok(await service.ForVenuesAsync([venueId], ct));
  }

  [HttpGet("venues/{venueId:guid}/tables")]
  [EndpointName("AvailableVenueTables")]
  public async Task<ApiResponse<OfferTable[]>> Tables(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<OfferTable[]>.Ok(await service.AvailableTables(venueId, ct));
  }

  [HttpGet("venues/{venueId:guid}/tickets")]
  [EndpointName("AvailableVenueTickets")]
  public async Task<ApiResponse<TicketOption[]>> Tickets(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<TicketOption[]>.Ok(await service.AvailableTickets(venueId, ct));
  }

  [Authorize]
  [HttpPost("bookings/holds")]
  [EnableRateLimiting(BookingWriteLimit.Policy)]
  [EndpointName("HoldBooking")]
  public async Task<ApiResponse<BookingItem>> Hold(HoldInput input, CancellationToken ct)
  {
    return ApiResponse<BookingItem>.Ok(await service.Hold(input, ct));
  }

  [Authorize]
  [HttpGet("me/bookings/{id:guid}")]
  [EndpointName("MyBookingDetails")]
  public async Task<ApiResponse<BookingItem>> Details(Guid id, CancellationToken ct)
  {
    return ApiResponse<BookingItem>.Ok(await service.MyBooking(id, ct));
  }

  [Authorize]
  [HttpGet("me/bookings")]
  [EndpointName("MyBookings")]
  public async Task<ApiResponse<BookingItem[]>> Bookings(CancellationToken ct, [FromQuery] int? limit = null,
    [FromQuery] DateTimeOffset? before = null, [FromQuery] Guid? beforeId = null)
  {
    return ApiResponse<BookingItem[]>.Ok(await service.MyBookings(ct, limit, before, beforeId));
  }

  [Authorize]
  [HttpPost("me/bookings/{id:guid}/checkout")]
  [EnableRateLimiting(BookingWriteLimit.Policy)]
  [EndpointName("CheckoutBooking")]
  public async Task<ApiResponse<BookingItem>> Checkout(Guid id, CancellationToken ct,
    [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] BookingCheckoutInput? input = null)
  {
    return ApiResponse<BookingItem>.Ok(await service.Checkout(id, input, ct));
  }

  [Authorize]
  [HttpPost("me/bookings/{id:guid}/release")]
  [EnableRateLimiting(BookingWriteLimit.Policy)]
  [EndpointName("ReleaseBookingHold")]
  public async Task<ApiResponse<BookingItem>> Release(Guid id, CancellationToken ct)
  {
    return ApiResponse<BookingItem>.Ok(await service.ReleaseHold(id, ct));
  }

  [HttpPost("deals/{dealId:guid}/engagement")]
  [EndpointName("TrackDealEngagement")]
  public async Task<ApiResponse<bool>> Engagement(Guid dealId, EngagementInput input, CancellationToken ct)
  {
    await service.Track(dealId, input, ct);
    return ApiResponse<bool>.Ok(true);
  }

  [AllowAnonymous]
  [HttpPost("payments/bookings/callback")]
  [EndpointName("BookingPaymentCallback")]
  [RequestSizeLimit(65536)]
  public async Task<ApiResponse<bool>> Callback(CancellationToken ct)
  {
    const int maximum = 65536;
    var payload = new byte[maximum + 1];
    int length;
    try
    {
      length = await Request.Body.ReadAtLeastAsync(payload, payload.Length, throwOnEndOfStream: false, cancellationToken: ct);
    }
    catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
    {
      throw new CommerceException("The payment event exceeds the size limit.", 413);
    }
    if (length > maximum)
    {
      throw new CommerceException("The payment event exceeds the size limit.", 413);
    }
    await service.Callback(payload[..length], Request.Headers[service.PaymentSignatureHeader], ct);
    return ApiResponse<bool>.Ok(true);
  }

  [AllowAnonymous]
  [HttpGet("payments/bookings/return/{id:guid}")]
  [EndpointName("BookingPaymentReturn")]
  [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
  public ContentResult PaymentReturn(Guid id)
  {
    Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
    Response.Headers["Referrer-Policy"] = "no-referrer";
    var language = Request.GetTypedHeaders().AcceptLanguage?.Where(l => l.Quality != 0).OrderByDescending(l => l.Quality ?? 1)
      .Select(l => l.Value.Value?.Split('-')[0]).FirstOrDefault(l => l is "th" or "en");
    var thai = language == "th";
    var title = thai ? "การจองของคุณ" : "Your Cozy booking";
    var guidance = thai ? "เปิดการจองในแอป Cozy เพื่อตรวจสอบสถานะการชำระเงินและบัตรเข้างาน" :
      "Open your booking in Cozy to check its payment status and passes.";
    var link = thai ? "กลับไปที่ Cozy" : "Return to Cozy";
    return Content($"""
      <!doctype html><html lang="{(thai ? "th" : "en")}"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
      <title>{title}</title><main><h1>{title}</h1><p>{guidance}</p>
      <a href="cozy://booking/{id:D}">{link}</a></main></html>
      """, "text/html; charset=utf-8");
  }
}
