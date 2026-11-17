namespace Cozy.Contracts.Features.Genres;


public enum GenresErrorCode
{
  [ApiError(404, "ไม่พบแนวเพลงนี้")] GenreNotFound = 1700
}
