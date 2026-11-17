namespace Cozy.Features.Identity.VerifyOtp;

public sealed class VerifyOtpEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        VerifyOtpRequest.RouteTemplate,
        async (VerifyOtpRequest command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(VerifyOtpRequest.RouteName)
      .WithTags("Auth")
      .AllowAnonymous();
}
