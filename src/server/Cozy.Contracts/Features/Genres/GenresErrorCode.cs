namespace Cozy.Contracts.Features.Genres;


public enum GenresErrorCode
{
  [ApiError(404, "Genre not found.")] GenreNotFound = 1700
}
