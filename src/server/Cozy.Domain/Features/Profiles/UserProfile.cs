namespace Cozy.Domain.Features.Profiles;

using System.Text;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;

public sealed class UserProfile
{
  private UserProfile() { }

  public UserId UserId { get; private set; }
  public DateOnly? BirthDate { get; private set; }
  public string Bio { get; private set; } = "";
  public long Version { get; private set; }
  public Guid? AvatarMediaId { get; private set; }
  public string[] FavoriteArtists { get; private set; } = [];
  public void SetFavoriteArtists(string[] artists)
  {
    if (artists is null || artists.Length > 12 || artists.Any(x => string.IsNullOrWhiteSpace(x) || x.Trim().EnumerateRunes().Count() > 60))
      throw new DomainException("profile_invalid", "Choose up to twelve artist names of at most sixty characters.");
    FavoriteArtists = artists.Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  }
  public void SetAvatar(Guid? mediaId)
  {
    if (mediaId == Guid.Empty) throw new DomainException("profile_invalid", "The avatar is invalid.");
    AvatarMediaId = mediaId;
    Version = checked(Version + 1);
  }

  public static UserProfile Create(UserId userId)
  {
    if (userId.Value == Guid.Empty)
      throw new DomainException("profile_invalid", "A profile owner is required.");
    return new UserProfile { UserId = userId };
  }

  public void Update(string bio, DateOnly? birthDate, long expectedVersion, DateOnly today)
  {
    if (expectedVersion != Version)
      throw new DomainException("profile_version_conflict", "The profile version is out of date.");
    if (bio is null || bio.Trim().EnumerateRunes().Count() > 500 || birthDate > today)
      throw new DomainException("profile_invalid", "The profile information is invalid.");

    var nextVersion = checked(Version + 1);
    Bio = bio.Trim();
    BirthDate = birthDate;
    Version = nextVersion;
  }
}
