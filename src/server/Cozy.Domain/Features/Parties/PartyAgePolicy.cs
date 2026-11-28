namespace Cozy.Domain.Features.Parties;

using Cozy.Domain.Common;

public static class PartyAgePolicy
{
  public static int AgeAt(DateOnly birthDate, DateOnly eventDate)
  {
    if (birthDate > eventDate)
      throw new DomainException("party_birth_date_invalid", "Birth date cannot be after the event day.");
    var years = eventDate.Year - birthDate.Year;
    return birthDate.AddYears(years) > eventDate ? years - 1 : years;
  }

  public static bool Eligible(DateOnly birthDate, DateOnly eventDate, int minimumAge, int? maximumAge)
  {
    if (minimumAge < 20)
      throw new DomainException("party_age_range_invalid", "The minimum party age must be at least twenty.");
    if (maximumAge is { } maximum && maximum < minimumAge)
      throw new DomainException("party_age_range_invalid", "The maximum age cannot be below the minimum.");
    var age = AgeAt(birthDate, eventDate);
    return age >= minimumAge && (maximumAge is null || age <= maximumAge.Value);
  }
}
