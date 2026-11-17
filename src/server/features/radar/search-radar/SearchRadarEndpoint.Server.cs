namespace Cozy.Features.Radar.SearchRadar;

public sealed class SearchRadarEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        SearchRadar.Route.Pattern,
        async (
          double latitude,
          double longitude,
          double radiusKm,
          Guid[]? genreIds,
          int? take,
          ISender sender,
          CancellationToken cancellationToken) =>
          (await sender.Send(
            new SearchRadar.Query(latitude, longitude, radiusKm, genreIds, take ?? 30),
            cancellationToken)).ToHttpResult())
      .WithName(SearchRadar.Route.Name)
      .WithTags("Radar")
      .AllowAnonymous();
}
