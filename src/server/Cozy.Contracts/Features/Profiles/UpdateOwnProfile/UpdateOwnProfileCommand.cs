namespace Cozy.Contracts.Features.Profiles.UpdateOwnProfile;

using System.Text;

[method: System.Text.Json.Serialization.JsonConstructor]
public sealed record UpdateOwnProfileCommand(
  string DisplayName,
  string Bio,
  DateOnly? BirthDate,
  Guid[] GenreIds,
  long ExpectedVersion,
  string[]? FavoriteArtists = null) : IRequest<Result<OwnProfileDto>>
{
  public UpdateOwnProfileCommand(string displayName, string bio, DateOnly? birthDate, Guid[] genreIds, long expectedVersion)
    : this(displayName, bio, birthDate, genreIds, expectedVersion, null) { }
  public const string RouteTemplate = "api/v1/me/profile";
  public const string RouteName = "profiles.update-own";
  public string Path => RouteTemplate;
}

public sealed class UpdateOwnProfileValidator : AbstractValidator<UpdateOwnProfileCommand>
{
  public UpdateOwnProfileValidator(TimeProvider timeProvider)
  {
    RuleFor(command => command.DisplayName)
      .Must(name => name is not null && name.Trim().EnumerateRunes().Count() is >= 1 and <= 80)
      .WithMessage("Display name must contain between 1 and 80 characters.");
    RuleFor(command => command.Bio)
      .Must(bio => bio is not null && bio.Trim().EnumerateRunes().Count() <= 500)
      .WithMessage("Bio is required and must contain no more than 500 characters.");
    RuleFor(command => command.BirthDate)
      .Must(date => date is null || date <= DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime))
      .WithMessage("Birth date cannot be in the future.");
    RuleFor(command => command.GenreIds)
      .Must(ids => ids is { Length: > 0 } && ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Length)
      .WithMessage("Select distinct, non-empty genre identifiers.");
    RuleFor(command => command.ExpectedVersion).GreaterThanOrEqualTo(0);
    RuleFor(command => command.FavoriteArtists).Must(names => names is null ||
      names.Length <= 12 && names.All(x => !string.IsNullOrWhiteSpace(x) && x.Trim().EnumerateRunes().Count() <= 60));
  }
}
