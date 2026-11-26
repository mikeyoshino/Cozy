namespace Cozy.Contracts.Features.Artists;


public enum ArtistsErrorCode
{
  [ApiError(404, "Artist not found.")] ArtistNotFound = 1150
}
