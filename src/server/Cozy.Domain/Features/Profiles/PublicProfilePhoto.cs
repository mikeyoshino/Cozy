namespace Cozy.Domain.Features.Profiles;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;

public sealed class PublicProfilePhoto
{
  private PublicProfilePhoto() { }

  public UserId UserId { get; private set; }
  public Guid MediaId { get; private set; }
  public int Position { get; private set; }

  public static PublicProfilePhoto Create(UserId userId, Guid mediaId, int position)
  {
    if (userId.Value == Guid.Empty || mediaId == Guid.Empty || position is < 0 or > 8)
      throw new DomainException("profile_invalid", "A public photo requires an owner, media and a position from zero to eight.");
    return new PublicProfilePhoto { UserId = userId, MediaId = mediaId, Position = position };
  }
}
