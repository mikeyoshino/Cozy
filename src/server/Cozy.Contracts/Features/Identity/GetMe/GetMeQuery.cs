namespace Cozy.Contracts.Features.Identity.GetMe;

public sealed record GetMeQuery : IRequest<Result<GetMeResponse>>
{
  public const string RouteTemplate = "api/v1/me";
  public const string RouteName = "me-get";

  public string Path => RouteTemplate;
}

public sealed record GetMeResponse(Guid Id, string? PhoneNumber, string DisplayName, string Role, bool IsVerified, string? Email = null);
