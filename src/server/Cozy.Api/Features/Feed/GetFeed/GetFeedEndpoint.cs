namespace Cozy.Features.Feed.GetFeed;

public sealed class GetFeedEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetFeedRequest.RouteTemplate,
        async (int? page, int? pageSize, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new GetFeedRequest(page ?? 1, pageSize ?? 20), cancellationToken)).ToHttpResult())
      .WithName(GetFeedRequest.RouteName)
      .WithTags("Feed")
      .AllowAnonymous();
}
