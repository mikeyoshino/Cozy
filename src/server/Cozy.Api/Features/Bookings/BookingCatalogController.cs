namespace Cozy.Api.Features.Bookings;

using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Bookings;
using Cozy.Infrastructure.Features.Promotions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[AllowAnonymous]
[ApiController]
[Route("api/v1/venues/{venueId:guid}")]
public sealed class BookingCatalogController(CommerceService service) : ControllerBase
{
  [HttpGet("booking-calendar")]
  [EndpointName("PublicBookingCalendar")]
  public async Task<ApiResponse<BookingCalendar>> PublicBookingCalendar(Guid venueId, DateOnly? from, DateOnly? to, CancellationToken ct)
  {
    return ApiResponse<BookingCalendar>.Ok(await service.BookingCalendar(venueId, from, to, ct));
  }

  [HttpGet("booking-options")]
  [EndpointName("PublicBookingOptions")]
  public async Task<ApiResponse<BookingOptions>> PublicBookingOptions(Guid venueId, [FromQuery] DateOnly serviceDate, int? partySize, CancellationToken ct)
  {
    return ApiResponse<BookingOptions>.Ok(await service.BookingOptions(venueId, serviceDate, partySize, ct));
  }
}
