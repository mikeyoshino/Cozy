namespace Cozy.Contracts.Features.Venues;


public enum VenuesErrorCode
{
  [ApiError(404, "The requested venue was not found.")] VenueNotFound = 1100,
  [ApiError(422, "A venue must have at least one genre.")] GenreRequired = 1101,
  [ApiError(403, "Only the venue owner can perform this action.")] NotOwner = 1102
}
