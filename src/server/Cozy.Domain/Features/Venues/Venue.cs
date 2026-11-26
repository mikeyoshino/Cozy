namespace Cozy.Domain.Features.Venues;

using Cozy.Domain.Common;

public readonly record struct VenueId(Guid Value);

/// <summary>A nightlife venue. Owns its location, genres and ownership.</summary>
public sealed class Venue : AggregateRoot<VenueId>
{
  private Venue() : base(default)
  {
    Name = null!;
    AddressLine = null!;
  }

  private Venue(VenueId id, string name, string addressLine, double latitude, double longitude, Guid ownerUserId) : base(id)
  {
    Name = Guard.NotEmpty(name, nameof(name)).Trim();
    AddressLine = Guard.NotEmpty(addressLine, nameof(addressLine)).Trim();
    Latitude = Guard.Latitude(latitude, nameof(latitude));
    Longitude = Guard.Longitude(longitude, nameof(longitude));
    OwnerUserId = Guard.NotEmpty(ownerUserId, nameof(ownerUserId));
  }

  public string Name { get; private set; }

  public string AddressLine { get; private set; }

  public string? VenueType { get; private set; }

  /// <summary>Optional neighbourhood label (e.g. "Thonglor") shown next to the venue name.</summary>
  public string? Area { get; private set; }

  public double Latitude { get; private set; }

  public double Longitude { get; private set; }

  public Guid OwnerUserId { get; private set; }

  public string TimeZoneId { get; private set; } = "Asia/Bangkok";

  public bool IsActive { get; private set; } = true;

  /// <summary>Music genres the venue plays; drives the radar filter and the community matching.</summary>
  public List<Guid> GenreIds { get; private set; } = [];

  public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

  public static Venue Create(
    string name,
    string addressLine,
    double latitude,
    double longitude,
    Guid ownerUserId,
    IEnumerable<Guid>? genreIds = null,
    string? area = null,
    string timeZoneId = "Asia/Bangkok")
  {
    var venue = new Venue(new VenueId(Guid.NewGuid()), name, addressLine, latitude, longitude, ownerUserId);

    venue.ChangeGenres(genreIds);
    venue.Area = TrimToNull(area);

    if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone))
    {
      throw new DomainException("venue_zone_invalid", "Unknown venue time zone.");
    }

    venue.TimeZoneId = zone.HasIanaId || !TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var ianaId) ? zone.Id : ianaId;
    return venue;
  }

  public static Venue Register(string name, string venueType, string address, double latitude, double longitude, Guid ownerId)
  {
    return new Venue(new VenueId(Guid.NewGuid()), name, address, latitude, longitude, ownerId)
    {
      VenueType = venueType
    };
  }

  public void UpdateDetails(string name, string addressLine, double latitude, double longitude)
  {
    Name = Guard.NotEmpty(name, nameof(name)).Trim();
    AddressLine = Guard.NotEmpty(addressLine, nameof(addressLine)).Trim();
    Latitude = Guard.Latitude(latitude, nameof(latitude));
    Longitude = Guard.Longitude(longitude, nameof(longitude));
  }

  public void ChangeGenres(IEnumerable<Guid>? genreIds)
  {
    GenreIds = (genreIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();

    if (GenreIds.Count == 0)
    {
      throw new DomainException("venue_genre_required", "a venue must have at least one genre");
    }
  }

  public void Deactivate() => IsActive = false;

  public bool IsOwnedBy(Guid userId) => OwnerUserId == userId;

  private static string? TrimToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
