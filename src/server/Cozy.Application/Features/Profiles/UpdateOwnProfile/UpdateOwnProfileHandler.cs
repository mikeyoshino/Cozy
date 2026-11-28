namespace Cozy.Application.Features.Profiles.UpdateOwnProfile;

using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.UpdateOwnProfile;
using Cozy.Domain.Features.Genres;
using Cozy.Domain.Features.Profiles;

public sealed class UpdateOwnProfileHandler(
  IUnitOfWork unitOfWork, ICurrentUser currentUser, ISocialTransactionLocks locks, TimeProvider timeProvider)
  : IRequestHandler<UpdateOwnProfileCommand, Result<OwnProfileDto>>
{
  public Task<Result<OwnProfileDto>> Handle(UpdateOwnProfileCommand command, CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated || currentUser.UserId == Guid.Empty)
      return Task.FromResult<Result<OwnProfileDto>>(ApiError.From(CommonErrorCode.Unauthorized));

    var userId = new UserId(currentUser.UserId);
    return unitOfWork.ExecuteInTransactionAsync<Result<OwnProfileDto>>(async () =>
    {
      await locks.LockProfileAsync(userId.Value, cancellationToken);
      var user = await unitOfWork.Repository<User>().FindByKeyAsync([userId], cancellationToken);
      if (user is null)
        return ApiError.From(IdentityErrorCode.UserNotFound);

      var profiles = unitOfWork.Repository<UserProfile>();
      var profile = await profiles.FindByKeyAsync([userId], cancellationToken);
      var genreIds = command.GenreIds.Select(id => new GenreId(id)).ToArray();
      var genres = await unitOfWork.Repository<Genre>().ListAsync(genre => genreIds.Contains(genre.Id), cancellationToken);
      if (genres.Count != genreIds.Length)
        return ApiError.From(ProfilesErrorCode.InvalidGenre);
      if ((profile?.Version ?? 0) != command.ExpectedVersion)
        return ApiError.From(ProfilesErrorCode.ProfileVersionConflict);

      var isNew = profile is null;
      profile ??= UserProfile.Create(userId);
      profile.Update(command.Bio, command.BirthDate, command.ExpectedVersion,
        DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime));
      if (command.FavoriteArtists is not null) profile.SetFavoriteArtists(command.FavoriteArtists);
      user.Rename(command.DisplayName);
      if (isNew)
        profiles.Add(profile);

      var preferences = unitOfWork.Repository<UserGenre>();
      var existing = await preferences.ListAsync(preference => preference.UserId == userId, cancellationToken);
      var requested = genreIds.ToHashSet();
      foreach (var preference in existing.Where(preference => !requested.Contains(preference.GenreId)))
        preferences.Remove(preference);
      var retained = existing.Select(preference => preference.GenreId).ToHashSet();
      foreach (var genreId in requested.Where(genreId => !retained.Contains(genreId)))
        preferences.Add(UserGenre.Create(userId, genreId));

      await unitOfWork.SaveChangesAsync(cancellationToken);
      return await OwnProfileProjection.ReadAsync(unitOfWork, user, profile, cancellationToken);
    }, cancellationToken, shouldCommit: result => result.IsSuccess);
  }
}
