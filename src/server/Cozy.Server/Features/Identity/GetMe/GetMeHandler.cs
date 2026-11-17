namespace Cozy.Features.Identity.GetMe;

using Cozy.Platform.Identity;

public sealed class GetMeHandler(IUserStore userStore, ICurrentUser currentUser)
  : IRequestHandler<GetMeRequest, Result<GetMeResponse>>
{
  public async Task<Result<GetMeResponse>> Handle(
    GetMeRequest query,
    CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated)
    {
      return ApiError.From(CommonErrorCode.Unauthorized);
    }

    var user = await userStore.GetAsync(new UserId(currentUser.UserId), cancellationToken);

    return user is null
      ? ApiError.From(IdentityErrorCode.UserNotFound)
      : new GetMeResponse(
        user.Id.Value,
        user.PhoneNumber,
        user.DisplayName,
        user.Role.ToString(),
        user.IsVerified);
  }
}
