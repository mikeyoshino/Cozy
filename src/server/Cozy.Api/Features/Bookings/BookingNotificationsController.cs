namespace Cozy.Api.Features.Bookings;

using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Promotions;
using Cozy.Infrastructure.Features.Promotions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[Authorize]
[ApiController]
[Route("api/v1/me")]
public sealed class BookingNotificationsController(CommerceService service) : ControllerBase
{
  [HttpGet("notification-preferences/{venueId:guid}")]
  [EndpointName("GetBookingNotificationPreference")]
  public async Task<ApiResponse<NotificationPreference>> Preference(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<NotificationPreference>.Ok(await service.GetPreference(venueId, ct));
  }

  [HttpPut("notification-preferences/{venueId:guid}")]
  [EndpointName("SetBookingNotificationPreference")]
  public async Task<ApiResponse<NotificationPreference>> SetPreference(Guid venueId, SetNotificationPreference input, CancellationToken ct)
  {
    return ApiResponse<NotificationPreference>.Ok(await service.SetPreference(venueId, input, ct));
  }

  [HttpGet("notifications")]
  [EndpointName("MyBookingNotifications")]
  public async Task<ApiResponse<BookingNotification[]>> Inbox(CancellationToken ct)
  {
    return ApiResponse<BookingNotification[]>.Ok(await service.Inbox(ct));
  }

  [HttpPost("notifications/{id:guid}/read")]
  [EndpointName("ReadBookingNotification")]
  public async Task<ApiResponse<BookingNotification>> Read(Guid id, CancellationToken ct)
  {
    return ApiResponse<BookingNotification>.Ok(await service.MarkRead(id, ct));
  }
}
