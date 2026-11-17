namespace Cozy.Features.Radar.SearchRadar;

public sealed class SearchRadarEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        SearchRadarRequest.RouteTemplate,
        async (
          double latitude,
          double longitude,
          double radiusKm,
          Guid[]? genreIds,
          int? take,
          ISender sender,
          CancellationToken cancellationToken) =>
          (await sender.Send(
            new SearchRadarRequest(latitude, longitude, radiusKm, genreIds, take ?? 30),
            cancellationToken)).ToHttpResult())
      .WithName(SearchRadarRequest.RouteName)
      .WithTags("Radar")
      .AllowAnonymous();
}
