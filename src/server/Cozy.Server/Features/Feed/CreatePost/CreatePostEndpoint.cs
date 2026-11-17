namespace Cozy.Features.Feed.CreatePost;

public sealed class CreatePostEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CreatePostRequest.RouteTemplate,
        async (CreatePostRequest command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(CreatePostRequest.RouteName)
      .WithTags("Feed")
      .RequireAuthorization();
}
