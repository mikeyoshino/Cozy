namespace Cozy.Contracts.Club;

public sealed record OnboardingRegistration(
  string? Email, string? Password, string? ConfirmPassword, string? VenueName,
  string? VenueType, string? Address, double? Latitude, double? Longitude)
{
  public const string Route = "api/v1/club/onboarding/register";
}

public sealed record OnboardingLogin(string? Email, string? Password)
{
  public const string Route = "api/v1/club/onboarding/login";
}

public sealed record OnboardingCreated(Guid OwnerId, Guid VenueId);

public sealed record OnboardingSession(string AccessToken, DateTimeOffset ExpiresAt);
