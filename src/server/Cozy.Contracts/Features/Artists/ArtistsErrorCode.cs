namespace Cozy.Contracts.Features.Artists;


public enum ArtistsErrorCode
{
  [ApiError(404, "ไม่พบศิลปินที่ระบุ")] ArtistNotFound = 1150
}
