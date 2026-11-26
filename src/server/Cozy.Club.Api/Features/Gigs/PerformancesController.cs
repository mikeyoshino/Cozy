namespace Cozy.Club.Api.Features.Gigs;

using System.Text.Json;
using Cozy.Api.Shared.Controllers;
using Cozy.Application.Features.Gigs;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/club/venues/{venueId:guid}")]
public sealed class PerformancesController(IScheduleService schedule) : ApiControllerBase
{
  [HttpGet("performances")]
  [EndpointName("club-calendar")]
  public async Task<IActionResult> Calendar(Guid venueId, DateOnly? from, DateOnly? to, CancellationToken ct)
  {
    return ToActionResult(await schedule.Calendar(venueId, from, to, ct));
  }

  [HttpGet("performances/{id:guid}/follow-ups")]
  [EndpointName("club-performance-follow-ups")]
  public async Task<IActionResult> FollowUps(Guid venueId, Guid id, CancellationToken ct)
  {
    return ToActionResult(await schedule.FollowUps(venueId, id, ct));
  }

  [HttpGet("performances/{id:guid}/occurrences")]
  [EndpointName("club-performance-occurrences")]
  public async Task<IActionResult> Occurrences(Guid venueId, Guid id, CancellationToken ct)
  {
    return ToActionResult(await schedule.Occurrences(venueId, id, ct));
  }

  [HttpGet("artists")]
  [EndpointName("club-artists")]
  public async Task<IActionResult> Artists(Guid venueId, string? q, CancellationToken ct)
  {
    return ToActionResult(await schedule.Artists(venueId, q, ct));
  }

  [HttpGet("artists/genres")]
  [EndpointName("club-artist-genres")]
  public async Task<IActionResult> Genres(Guid venueId, CancellationToken ct)
  {
    return ToActionResult(await schedule.Genres(venueId, ct));
  }

  [HttpPost("artists/genres")]
  [EndpointName("club-artist-genre-add")]
  public async Task<IActionResult> AddGenre(Guid venueId, AddGenre input, CancellationToken ct)
  {
    return ToActionResult(await schedule.AddGenre(venueId, input, ct));
  }

  [HttpPost("artists")]
  [Consumes("application/json", "text/json", "application/*+json")]
  [EndpointName("club-artist-add")]
  public async Task<IActionResult> AddArtist(Guid venueId, ArtistDetails input, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.SaveArtist(venueId, null, input, key, ct));
  }

  [HttpDelete("artists/{id:guid}")]
  [EndpointName("club-artist-delete")]
  public async Task<IActionResult> DeleteArtist(Guid venueId, Guid id, [FromQuery] int version, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.DeleteArtist(venueId, id, version, key, ct));
  }

  [HttpPut("artists/{id:guid}")]
  [Consumes("application/json", "text/json", "application/*+json")]
  [EndpointName("club-artist-edit")]
  public async Task<IActionResult> EditArtist(Guid venueId, Guid id, ArtistDetails input, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.SaveArtist(venueId, id, input, key, ct));
  }

  [HttpPost("artists")]
  [Consumes("multipart/form-data")]
  [ApiExplorerSettings(IgnoreApi = true)]
  [EndpointName("club-artist-add-with-image")]
  public Task<IActionResult> AddArtistWithImage(Guid venueId, [FromForm] string? details, [FromForm] IFormFile? image,
    [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return SaveArtistWithImage(venueId, null, details, image, key, ct);
  }

  [HttpPut("artists/{id:guid}")]
  [Consumes("multipart/form-data")]
  [ApiExplorerSettings(IgnoreApi = true)]
  [EndpointName("club-artist-edit-with-image")]
  public Task<IActionResult> EditArtistWithImage(Guid venueId, Guid id, [FromForm] string? details, [FromForm] IFormFile? image,
    [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return SaveArtistWithImage(venueId, id, details, image, key, ct);
  }

  private async Task<IActionResult> SaveArtistWithImage(Guid venueId, Guid? artistId, string? details, IFormFile? image,
    Guid key, CancellationToken ct)
  {
    if (image is not { Length: > 0 and <= ArtistImageUpload.MaxBytes })
    {
      return ToActionResult<MutationResult>(ApiError.From(CommonErrorCode.ValidationFailed, "Select a JPG or PNG image up to 5 MB."));
    }

    ArtistDetails? input = null;
    if (!string.IsNullOrWhiteSpace(details))
    {
      try
      {
        input = JsonSerializer.Deserialize<ArtistDetails>(details, JsonSerializerOptions.Web);
      }
      catch (JsonException)
      {
        return ToActionResult<MutationResult>(ApiError.From(CommonErrorCode.ValidationFailed, "The artist details are invalid."));
      }
    }

    if (input is null)
    {
      return ToActionResult<MutationResult>(ApiError.From(CommonErrorCode.ValidationFailed, "The artist details are invalid."));
    }

    using var stream = image.OpenReadStream();
    var bytes = new byte[(int)image.Length];
    await stream.ReadExactlyAsync(bytes, ct);
    return ToActionResult(await schedule.SaveArtist(venueId, artistId, input, key, ct, bytes));
  }

  [HttpPost("stages")]
  [EndpointName("club-stage-add")]
  public async Task<IActionResult> Stage(Guid venueId, AddStage input, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.AddStage(venueId, input, key, ct));
  }

  [HttpPost("performances")]
  [EndpointName("club-performance-add")]
  public async Task<IActionResult> Create(Guid venueId, PerformanceDetails input, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.Save(venueId, null, input, key, ct));
  }

  [HttpPut("performances/{id:guid}")]
  [EndpointName("club-performance-edit")]
  public async Task<IActionResult> Edit(Guid venueId, Guid id, PerformanceDetails input, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.Save(venueId, id, input, key, ct));
  }

  [HttpPost("performances/{id:guid}/cancel")]
  [EndpointName("club-performance-cancel")]
  public async Task<IActionResult> Cancel(Guid venueId, Guid id, [FromQuery] int version, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.Cancel(venueId, id, version, key, ct));
  }

  [HttpPost("performances/{id:guid}/copy")]
  [EndpointName("club-performance-copy")]
  public async Task<IActionResult> Copy(Guid venueId, Guid id, CopyPerformance input, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.Copy(venueId, id, input, key, ct));
  }

  [HttpPost("performances/copy-week")]
  [EndpointName("club-performance-copy-week")]
  public async Task<IActionResult> CopyWeek(Guid venueId, CopyWeek input, [FromHeader(Name = "Idempotency-Key")] Guid key, CancellationToken ct)
  {
    return ToActionResult(await schedule.CopyWeek(venueId, input, key, ct));
  }
}
