namespace Cozy.Features.Identity.VerifyOtp;

public sealed class VerifyOtpEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        VerifyOtp.Route.Pattern,
        async (VerifyOtp.Command command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(VerifyOtp.Route.Name)
      .WithTags("Auth")
      .AllowAnonymous();
}
