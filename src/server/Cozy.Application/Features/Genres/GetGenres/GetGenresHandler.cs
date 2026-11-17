namespace Cozy.Application.Features.Genres.GetGenres;

using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Domain.Features.Genres;

public sealed class GetGenresHandler(IRepository<Genre> genres)
  : IRequestHandler<GetGenresQuery, Result<GetGenresResponse>>
{
  public async Task<Result<GetGenresResponse>> Handle(
    GetGenresQuery query,
    CancellationToken cancellationToken)
  {
    var ordered = await genres.Query()
      .OrderBy(genre => genre.SortOrder)
      .ToListAsync(cancellationToken);

    var items = ordered
      .Select(genre => new GenreDto(genre.Id.Value, genre.Slug, genre.Name))
      .ToList();

    return new GetGenresResponse(items);
  }
}
