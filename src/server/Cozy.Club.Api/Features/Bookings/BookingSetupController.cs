namespace Cozy.Club.Api.Features.Bookings;

using System.Text.Json;
using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Gigs;
using Cozy.Infrastructure.Features.Promotions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[Authorize]
[ApiController]
[Route("api/v1/club/venues/{venueId:guid}")]
public sealed class BookingSetupController(CommerceService service) : ControllerBase
{
  [HttpGet("booking-settings")]
  [EndpointName("ClubBookingSettings")]
  public async Task<ApiResponse<BookingSettings>> ClubBookingSettings(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<BookingSettings>.Ok(await service.GetBookingSettings(venueId, ct));
  }

  [HttpPut("booking-settings")]
  [EndpointName("ClubSaveBookingSettings")]
  public async Task<ApiResponse<BookingSettings>> ClubSaveBookingSettings(Guid venueId, BookingSettings input, CancellationToken ct)
  {
    return ApiResponse<BookingSettings>.Ok(await service.SaveBookingSettings(venueId, input, ct));
  }

  [HttpPut("booking-settings/with-cover")]
  [Consumes("multipart/form-data")]
  [RequestSizeLimit(ArtistImageUpload.MaxBytes + 64 * 1024)]
  [EndpointName("ClubSaveBookingSettingsWithCover")]
  public async Task<ApiResponse<BookingSettings>> ClubSaveBookingSettingsWithCover(Guid venueId, [FromForm] string settings, IFormFile image, CancellationToken ct)
  {
    if (image.Length is <= 0 or > ArtistImageUpload.MaxBytes)
    {
      throw new CommerceException("Select a JPG or PNG image up to 5 MB.", 422, "image");
    }
    BookingSettings? input;
    try
    {
      input = JsonSerializer.Deserialize<BookingSettings>(settings, JsonSerializerOptions.Web);
    }
    catch (JsonException)
    {
      input = null;
    }
    if (input is null)
    {
      throw new CommerceException("The booking settings are invalid.", 422, "settings");
    }
    using var stream = image.OpenReadStream();
    var bytes = new byte[(int)image.Length];
    await stream.ReadExactlyAsync(bytes, ct);
    return ApiResponse<BookingSettings>.Ok(await service.SaveBookingSettings(venueId, input, ct, bytes));
  }

  [HttpGet("booking-calendar/exceptions/{serviceDate}")]
  [EndpointName("ClubBookingException")]
  public async Task<ApiResponse<BookingException>> ClubBookingException(Guid venueId, DateOnly serviceDate, CancellationToken ct)
  {
    return ApiResponse<BookingException>.Ok(await service.GetBookingException(venueId, serviceDate, ct));
  }

  [HttpPut("booking-calendar/exceptions/{serviceDate}")]
  [EndpointName("ClubSaveBookingException")]
  public async Task<ApiResponse<BookingException>> ClubSaveBookingException(Guid venueId, DateOnly serviceDate, BookingException input, CancellationToken ct)
  {
    return ApiResponse<BookingException>.Ok(await service.SaveBookingException(venueId, serviceDate, input, ct));
  }

  [HttpGet("booking-nights/{serviceDate}")]
  [EndpointName("ClubBookingNight")]
  public async Task<ApiResponse<BookingNight>> ClubBookingNight(Guid venueId, DateOnly serviceDate, CancellationToken ct)
  {
    return ApiResponse<BookingNight>.Ok(await service.GetBookingNight(venueId, serviceDate, ct));
  }

  [HttpPut("booking-nights/{serviceDate}")]
  [EndpointName("ClubSaveBookingNight")]
  public async Task<ApiResponse<BookingNight>> ClubSaveBookingNight(Guid venueId, DateOnly serviceDate, BookingNight input, CancellationToken ct)
  {
    return ApiResponse<BookingNight>.Ok(await service.SaveBookingNight(venueId, serviceDate, input, ct));
  }

  [HttpPost("inventory/generate")]
  [EndpointName("ClubGenerateNightInventory")]
  public async Task<ApiResponse<InventoryGenerationResult>> ClubGenerateNightInventory(Guid venueId, GenerateInventory input, CancellationToken ct)
  {
    return ApiResponse<InventoryGenerationResult>.Ok(await service.GenerateNightInventory(venueId, input, ct));
  }

  [HttpGet("gigs/{gigId:guid}/ticket-types")]
  [EndpointName("ClubBookingTiers")]
  public async Task<ApiResponse<BookingTierItem[]>> ClubBookingTiers(Guid venueId, Guid gigId, CancellationToken ct)
  {
    return ApiResponse<BookingTierItem[]>.Ok(await service.BookingTiers(venueId, gigId, ct));
  }

  [HttpPost("gigs/{gigId:guid}/ticket-types")]
  [EndpointName("ClubCreateBookingTier")]
  public async Task<ApiResponse<BookingTierItem>> ClubCreateBookingTier(Guid venueId, Guid gigId, BookingTierInput input, CancellationToken ct)
  {
    return ApiResponse<BookingTierItem>.Ok(await service.SaveBookingTier(venueId, gigId, null, input, ct));
  }

  [HttpPut("gigs/{gigId:guid}/ticket-types/{id:guid}")]
  [EndpointName("ClubEditBookingTier")]
  public async Task<ApiResponse<BookingTierItem>> ClubEditBookingTier(Guid venueId, Guid gigId, Guid id, BookingTierInput input, CancellationToken ct)
  {
    return ApiResponse<BookingTierItem>.Ok(await service.SaveBookingTier(venueId, gigId, id, input, ct));
  }
}
