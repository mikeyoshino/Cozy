namespace Cozy.Contracts.Features.Parties;

public enum PartiesErrorCode
{
  [ApiError(404, "Party not found.")] PartyNotFound = 2000,
  [ApiError(409, "Party is closed.")] PartyClosed = 2001,
  [ApiError(409, "Party is full.")] PartyFull = 2002,
  [ApiError(403, "You are not eligible for this party's age policy.")] AgeIneligible = 2003
}
