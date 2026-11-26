namespace Cozy.Api.Shared.Controllers;

using Cozy.Application.Features.Gigs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

public static class ArtistMediaEndpoints
{
  public static void MapArtistMedia(this IEndpointRouteBuilder endpoints)
  {
    endpoints.MapGet("/media/artists/{venueId:guid}/{fileName}", (Guid venueId, string fileName, IArtistImageReader images, HttpContext context) =>
    {
      var image = images.Open(venueId, fileName);
      if (image is null)
      {
        return Results.NotFound();
      }

      context.Response.Headers.XContentTypeOptions = "nosniff";
      context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
      return Results.Stream(image, fileName.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "image/jpeg");
    }).AllowAnonymous();
  }
}
