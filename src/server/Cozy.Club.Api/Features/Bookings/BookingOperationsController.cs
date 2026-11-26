namespace Cozy.Club.Api.Features.Bookings;

using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Infrastructure.Features.Promotions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[Authorize]
[ApiController]
[Route("api/v1/club/venues/{venueId:guid}")]
public sealed class BookingOperationsController(CommerceService service) : ControllerBase
{
  [HttpGet("bookings")]
  [EndpointName("ClubBookingRoster")]
  public async Task<ApiResponse<BookingRosterPage>> Roster(Guid venueId, [FromQuery] DateOnly serviceDate, [FromQuery] BookingState? status, [FromQuery] string? q, string? cursor, CancellationToken ct, int limit = 40)
  {
    return ApiResponse<BookingRosterPage>.Ok(await service.Roster(venueId, serviceDate, status, q, limit, cursor, ct));
  }

  [HttpGet("bookings/{id:guid}")]
  [EndpointName("ClubBookingDetail")]
  public async Task<ApiResponse<StaffBookingDetails>> StaffBooking(Guid venueId, Guid id, CancellationToken ct)
  {
    return ApiResponse<StaffBookingDetails>.Ok(await service.StaffBooking(venueId, id, ct));
  }

  [HttpPost("bookings/{id:guid}/arrival")]
  [EndpointName("ClubRecordGroupArrival")]
  public async Task<ApiResponse<BookingArrivalResult>> RecordArrival(Guid venueId, Guid id, RecordBookingArrival input, CancellationToken ct)
  {
    return ApiResponse<BookingArrivalResult>.Ok(await service.RecordArrival(venueId, id, input, ct));
  }

  [HttpPost("ticketing/check-in")]
  [EndpointName("ClubScanAdmission")]
  public async Task<ApiResponse<BookingArrivalResult>> ScanTicket(Guid venueId, ScanNightTicket input, CancellationToken ct)
  {
    return ApiResponse<BookingArrivalResult>.Ok(await service.ScanTicket(venueId, input, ct));
  }

  [HttpGet("payment-exceptions")]
  [EndpointName("ClubPaymentExceptions")]
  public async Task<ApiResponse<PaymentCasePage>> PaymentCases(Guid venueId, string? cursor, CancellationToken ct, string status = "open", int limit = 40)
  {
    return ApiResponse<PaymentCasePage>.Ok(await service.PaymentCases(venueId, status, cursor, limit, ct));
  }

  [HttpGet("payment-exceptions/{id}")]
  [EndpointName("ClubPaymentExceptionDetail")]
  public async Task<ApiResponse<PaymentCase>> PaymentCaseDetail(Guid venueId, string id, CancellationToken ct)
  {
    return ApiResponse<PaymentCase>.Ok(await service.PaymentCaseDetail(venueId, id, ct));
  }

  [HttpPost("payment-exceptions/{id}/resolutions")]
  [EndpointName("ClubResolvePaymentException")]
  public async Task<ApiResponse<PaymentCase>> ResolveCase(Guid venueId, string id, ResolvePaymentCase input, CancellationToken ct)
  {
    return ApiResponse<PaymentCase>.Ok(await service.ResolveCase(venueId, id, input, ct));
  }
}
