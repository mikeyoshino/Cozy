namespace Cozy.Contracts.Features.Profiles;

public enum ProfilesErrorCode
{
  [ApiError(422, "Profile setup is incomplete.")] ProfileIncomplete = 1800,
  [ApiError(409, "The profile version is out of date.")] ProfileVersionConflict = 1801,
  [ApiError(422, "One or more selected genres are invalid.")] InvalidGenre = 1802
}
