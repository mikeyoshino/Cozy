namespace Cozy.Domain.Features.Artists;

using Cozy.Domain.Common;

public readonly record struct ArtistId(Guid Value);

/// <summary>Solo artist or band that can be booked by venues and followed by users.</summary>
public sealed class Artist : AggregateRoot<ArtistId>
{
  private Artist() : base(default) => Name = null!;

  private Artist(ArtistId id, string name, bool isBand) : base(id)
  {
    Name = name;
    IsBand = isBand;
  }

  public string Name { get; private set; }

  public string? Color { get; private set; }
  public Guid? SourceVenueId { get; private set; }
  public bool IsReviewed { get; private set; } = true;
  public int Version { get; private set; } = 1;

  public static Artist CreateLocal(Guid venueId, string name, bool isBand, IEnumerable<Guid> genres, string? imageUrl, string? color = null)
  {
    var artist = Create(name, isBand, genres, imageUrl: imageUrl);
    artist.Color = color;
    artist.SourceVenueId = Guard.NotEmpty(venueId, nameof(venueId));
    artist.IsReviewed = false;
    return artist;
  }

  public void UpdateLocal(string name, bool isBand, IEnumerable<Guid> genres, string? imageUrl, string? color = null)
  {
    if (SourceVenueId is null || IsReviewed)
    {
      throw new DomainException("artist_reviewed", "Reviewed profiles are centrally managed.");
    }

    Name = Guard.NotEmpty(name, nameof(name)).Trim();
    IsBand = isBand;
    ChangeGenres(genres);
    ImageUrl = TrimToNull(imageUrl);
    Color = color;
    Version++;
  }

  public void ApproveForCatalog()
  {
    if (IsReviewed)
    {
      return;
    }

    IsReviewed = true;
    Version++;
  }

  public string? Bio { get; private set; }

  /// <summary>Optional profile image shown on radar pins and artist lists.</summary>
  public string? ImageUrl { get; private set; }

  public bool IsBand { get; private set; }

  public List<Guid> GenreIds { get; private set; } = [];

  public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

  public static Artist Create(
    string name,
    bool isBand,
    IEnumerable<Guid>? genreIds = null,
    string? bio = null,
    string? imageUrl = null)
  {
    var artist = new Artist(new ArtistId(Guid.NewGuid()), Guard.NotEmpty(name, nameof(name)).Trim(), isBand);
    artist.ChangeGenres(genreIds);
    artist.Bio = bio?.Trim();
    artist.ImageUrl = TrimToNull(imageUrl);
    return artist;
  }

  public void ChangeGenres(IEnumerable<Guid>? genreIds)
  {
    GenreIds = (genreIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();

    if (GenreIds.Count == 0)
    {
      throw new DomainException("artist_genre_required", "an artist must have at least one genre");
    }
  }

  public void UpdateBio(string? bio) => Bio = bio?.Trim();

  private static string? TrimToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
