namespace Cozy.Contracts.Features.Gigs;


public enum GigsErrorCode
{
  [ApiError(404, "Performance not found.")] GigNotFound = 1200,
  [ApiError(422, "The start and end times must differ.")] InvalidTime = 1201,
  [ApiError(422, "A performance must have at least one artist.")] LineupRequired = 1202,
  [ApiError(403, "Only the venue owner can manage its schedule.")] NotVenueOwner = 1203
}
