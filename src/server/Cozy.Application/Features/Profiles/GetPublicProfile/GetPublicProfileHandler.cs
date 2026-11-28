namespace Cozy.Application.Features.Profiles.GetPublicProfile;

using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.GetPublicProfile;

public sealed class GetPublicProfileHandler(
  IUnitOfWork unitOfWork, ICurrentUser currentUser, ISocialTransactionLocks locks, IProfileDiscovery discovery)
  : IRequestHandler<GetPublicProfileQuery, Result<PublicProfileDto>>
{
  public Task<Result<PublicProfileDto>> Handle(GetPublicProfileQuery query, CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated || currentUser.UserId == Guid.Empty)
      return Task.FromResult<Result<PublicProfileDto>>(ApiError.From(CommonErrorCode.Unauthorized));

    var actor = new UserId(currentUser.UserId);
    return unitOfWork.ExecuteInTransactionAsync<Result<PublicProfileDto>>(async () =>
    {
      await locks.LockProfileAsync(actor.Value, cancellationToken);
      if (await unitOfWork.Repository<User>().FindByKeyAsync([actor], cancellationToken) is null)
        return ApiError.From(IdentityErrorCode.UserNotFound);
      var profile = await discovery.PublicAsync(actor.Value, query.UserId, cancellationToken);
      return profile is null ? ApiError.From(IdentityErrorCode.UserNotFound) : profile;
    }, cancellationToken, shouldCommit: result => result.IsSuccess);
  }
}
