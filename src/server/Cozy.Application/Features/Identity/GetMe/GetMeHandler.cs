namespace Cozy.Application.Features.Identity.GetMe;

using Cozy.Contracts.Features.Identity.GetMe;

public sealed class GetMeHandler(IRepository<User> users, ICurrentUser currentUser)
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

    var user = await users.FindAsync(
      user => user.Id == new UserId(currentUser.UserId),
      cancellationToken);

    return user is null
      ? ApiError.From(IdentityErrorCode.UserNotFound)
      : new GetMeResponse(
        user.Id.Value,
        user.PhoneNumber,
        user.DisplayName,
        user.Role.ToString(),
        user.IsVerified,
        user.Email);
  }
}
