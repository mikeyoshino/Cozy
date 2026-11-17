namespace Cozy.Features.Feed.GetFeed;

public sealed class GetFeedEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetFeed.Route.Pattern,
        async (int? page, int? pageSize, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new GetFeed.Query(page ?? 1, pageSize ?? 20), cancellationToken)).ToHttpResult())
      .WithName(GetFeed.Route.Name)
      .WithTags("Feed")
      .AllowAnonymous();
}
