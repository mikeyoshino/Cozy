namespace Cozy.Application.Features.Profiles.DiscoverProfiles;

using Cozy.Application.Common.Behaviors;
using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Domain.Features.Profiles;
using FluentValidation.Results;

public sealed class DiscoverProfilesHandler(
  IUnitOfWork unitOfWork, ICurrentUser currentUser, ISocialTransactionLocks locks,
  IProfileDiscovery discovery, IProfileDiscoveryCursor cursors)
  : IRequestHandler<DiscoverProfilesQuery, Result<DiscoveryPage>>
{
  public Task<Result<DiscoveryPage>> Handle(DiscoverProfilesQuery query, CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated || currentUser.UserId == Guid.Empty)
      return Task.FromResult<Result<DiscoveryPage>>(ApiError.From(CommonErrorCode.Unauthorized));

    var actor = new UserId(currentUser.UserId);
    return unitOfWork.ExecuteInTransactionAsync<Result<DiscoveryPage>>(async () =>
    {
      // Decode, rank and mint the next cursor against the same authoritative preference version.
      await locks.LockProfileAsync(actor.Value, cancellationToken);
      var user = await unitOfWork.Repository<User>().FindByKeyAsync([actor], cancellationToken);
      if (user is null)
        return ApiError.From(IdentityErrorCode.UserNotFound);
      var profile = await unitOfWork.Repository<UserProfile>().FindByKeyAsync([actor], cancellationToken);
      var preferences = await unitOfWork.Repository<UserGenre>()
        .ListAsync(preference => preference.UserId == actor, cancellationToken);
      DiscoveryKey? after = null;
      if (query.Cursor is not null)
      {
        after = cursors.Unprotect(query.Cursor, actor.Value, profile?.Version ?? 0);
        if (after is null || after.SharedCount > preferences.Count)
          throw new CozyValidationException([new ValidationFailure(nameof(query.Cursor),
            "The discovery cursor is invalid or out of date. Restart discovery.")]);
      }
      return await discovery.DiscoverAsync(actor.Value, after, query.Limit, cancellationToken);
    }, cancellationToken, shouldCommit: result => result.IsSuccess);
  }
}
