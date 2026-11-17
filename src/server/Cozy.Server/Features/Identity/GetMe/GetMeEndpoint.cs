namespace Cozy.Features.Identity.GetMe;

public sealed class GetMeEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetMeRequest.RouteTemplate,
        async (ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new GetMeRequest(), cancellationToken)).ToHttpResult())
      .WithName(GetMeRequest.RouteName)
      .WithTags("Auth")
      .RequireAuthorization();
}
