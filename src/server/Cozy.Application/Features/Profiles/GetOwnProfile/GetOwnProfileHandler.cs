namespace Cozy.Application.Features.Profiles.GetOwnProfile;

using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.GetOwnProfile;
using Cozy.Domain.Features.Profiles;

public sealed class GetOwnProfileHandler(
  IUnitOfWork unitOfWork, ICurrentUser currentUser, ISocialTransactionLocks locks)
  : IRequestHandler<GetOwnProfileQuery, Result<OwnProfileDto>>
{
  public Task<Result<OwnProfileDto>> Handle(GetOwnProfileQuery query, CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated || currentUser.UserId == Guid.Empty)
      return Task.FromResult<Result<OwnProfileDto>>(ApiError.From(CommonErrorCode.Unauthorized));

    var userId = new UserId(currentUser.UserId);
    return unitOfWork.ExecuteInTransactionAsync<Result<OwnProfileDto>>(async () =>
    {
      // The shared lock keeps the name, private fields and preferences at one version.
      await locks.LockProfileAsync(userId.Value, cancellationToken);
      var user = await unitOfWork.Repository<User>().FindByKeyAsync([userId], cancellationToken);
      if (user is null)
        return ApiError.From(IdentityErrorCode.UserNotFound);
      var profile = await unitOfWork.Repository<UserProfile>().FindByKeyAsync([userId], cancellationToken);
      return await OwnProfileProjection.ReadAsync(unitOfWork, user, profile, cancellationToken);
    }, cancellationToken, shouldCommit: result => result.IsSuccess);
  }
}
