namespace Cozy.Club.Web;

internal static class ArtistMediaEndpoints
{
  public static void MapArtistMedia(this WebApplication app)
  {
    app.MapGet("/media/artists/{venueId:guid}/{file}", async (Guid venueId, string file, IHttpClientFactory clients, HttpContext context, CancellationToken ct) =>
    {
      var extension = Path.GetExtension(file);
      var hash = Path.GetFileNameWithoutExtension(file);
      if (extension is not (".jpg" or ".png") || hash.Length != 64 || !hash.All(char.IsAsciiHexDigit))
      {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
      }

      using var client = clients.CreateClient("ArtistMedia");
      using var response = await client.GetAsync($"media/artists/{venueId:N}/{file}", HttpCompletionOption.ResponseHeadersRead, ct);
      context.Response.StatusCode = (int)response.StatusCode;
      if (!response.IsSuccessStatusCode)
      {
        return;
      }

      context.Response.ContentType = extension == ".png" ? "image/png" : "image/jpeg";
      context.Response.Headers.XContentTypeOptions = "nosniff";
      context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
      await response.Content.CopyToAsync(context.Response.Body, ct);
    });
  }
}
