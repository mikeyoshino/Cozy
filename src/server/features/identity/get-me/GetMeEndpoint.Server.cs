namespace Cozy.Features.Identity.GetMe;

public sealed class GetMeEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetMe.Route.Pattern,
        async (ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new GetMe.Query(), cancellationToken)).ToHttpResult())
      .WithName(GetMe.Route.Name)
      .WithTags("Auth")
      .RequireAuthorization();
}
