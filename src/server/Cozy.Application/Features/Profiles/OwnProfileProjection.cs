namespace Cozy.Application.Features.Profiles;

using Cozy.Contracts.Features.Profiles;
using Cozy.Domain.Features.Profiles;

internal static class OwnProfileProjection
{
  public static async Task<OwnProfileDto> ReadAsync(
    IUnitOfWork unitOfWork, User user, UserProfile? profile, CancellationToken cancellationToken)
  {
    var preferences = await unitOfWork.Repository<UserGenre>()
      .ListAsync(genre => genre.UserId == user.Id, cancellationToken);
    var photos = await unitOfWork.Repository<PublicProfilePhoto>()
      .ListAsync(photo => photo.UserId == user.Id, cancellationToken);
    return new OwnProfileDto(
      user.Id.Value,
      user.DisplayName,
      profile?.Bio ?? "",
      profile?.BirthDate,
      preferences.Select(preference => preference.GenreId.Value).Order().ToArray(),
      profile?.AvatarMediaId,
      photos.OrderBy(photo => photo.Position).Select(photo => photo.MediaId).ToArray(),
      profile?.Version ?? 0,
      preferences.Count == 0,
      profile?.BirthDate is null,
      profile?.FavoriteArtists ?? []);
  }
}
