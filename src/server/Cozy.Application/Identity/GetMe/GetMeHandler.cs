namespace Cozy.Application.Identity.GetMe;

using Cozy.Application.Abstractions;

public sealed class GetMeHandler(IUserRepository userRepository, ICurrentUser currentUser)
  : IRequestHandler<GetMeQuery, Result<GetMeResponse>>
{
  public async Task<Result<GetMeResponse>> Handle(
    GetMeQuery query,
    CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated)
    {
      return ApiError.From(CommonErrorCode.Unauthorized);
    }

    var user = await userRepository.GetAsync(new UserId(currentUser.UserId), cancellationToken);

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
