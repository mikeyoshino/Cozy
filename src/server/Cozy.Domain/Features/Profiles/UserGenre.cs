namespace Cozy.Domain.Features.Profiles;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Genres;
using Cozy.Domain.Features.Identity;

public sealed class UserGenre
{
  private UserGenre() { }

  public UserId UserId { get; private set; }
  public GenreId GenreId { get; private set; }

  public static UserGenre Create(UserId userId, GenreId genreId)
  {
    if (userId.Value == Guid.Empty || genreId.Value == Guid.Empty)
      throw new DomainException("profile_invalid", "A preference owner and genre are required.");
    return new UserGenre { UserId = userId, GenreId = genreId };
  }
}
