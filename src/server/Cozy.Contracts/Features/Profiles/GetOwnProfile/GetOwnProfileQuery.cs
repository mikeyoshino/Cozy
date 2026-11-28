namespace Cozy.Contracts.Features.Profiles.GetOwnProfile;

public sealed record GetOwnProfileQuery : IRequest<Result<OwnProfileDto>>
{
  public const string RouteTemplate = "api/v1/me/profile";
  public const string RouteName = "profiles.get-own";
  public string Path => RouteTemplate;
}

public sealed class GetOwnProfileValidator : AbstractValidator<GetOwnProfileQuery>;
