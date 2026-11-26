namespace Cozy.Contracts.Club;

public sealed record ClubAccount(Guid Id, string? DisplayName, string Role, string? Email = null)
{
  public const string Route = "api/v1/club/me";
}
