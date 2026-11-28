namespace Cozy.Contracts.Features.Profiles.GetPublicProfile;

public sealed record GetPublicProfileQuery(Guid UserId) : IRequest<Result<PublicProfileDto>>
{
  public const string RouteTemplate = "api/v1/profiles/{UserId:guid}";
  public const string RouteName = "profiles.get-public";
  public string Path => RouteTemplate.Replace("{UserId:guid}", UserId.ToString("D"), StringComparison.Ordinal);
}

public sealed class GetPublicProfileValidator : AbstractValidator<GetPublicProfileQuery>
{
  public GetPublicProfileValidator() => RuleFor(query => query.UserId).NotEmpty();
}
