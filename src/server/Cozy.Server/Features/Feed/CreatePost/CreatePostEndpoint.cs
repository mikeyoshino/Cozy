namespace Cozy.Features.Feed.CreatePost;

public sealed class CreatePostEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CreatePost.Route.Pattern,
        async (CreatePost.Command command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(CreatePost.Route.Name)
      .WithTags("Feed")
      .RequireAuthorization();
}
