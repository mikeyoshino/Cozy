namespace Cozy.Contracts.Features.Genres.GetGenres;

public sealed record GetGenresQuery : IRequest<Result<GetGenresResponse>>
{
  public const string RouteTemplate = "api/v1/genres";
  public const string RouteName = "genres-get";

  public string Path => "api/v1/genres";
}

public sealed record GetGenresResponse(IReadOnlyList<GenreDto> Genres);

public sealed record GenreDto(Guid Id, string Slug, string Name);
