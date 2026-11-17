namespace Cozy.Features.Identity.GetMe;

using Cozy.Platform.Identity;

public sealed class GetMeHandler(IUserStore userStore, ICurrentUser currentUser)
  : IRequestHandler<GetMe.Query, Result<GetMe.Response>>
{
  public async Task<Result<GetMe.Response>> Handle(
    GetMe.Query query,
    CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated)
    {
      return ApiProblem.Unauthorized("sign-in required");
    }

    var user = await userStore.GetAsync(new UserId(currentUser.UserId), cancellationToken);

    return user is null
      ? ApiProblem.NotFound("user_not_found", "ไม่พบผู้ใช้นี้")
      : new GetMe.Response(
        user.Id.Value,
        user.PhoneNumber,
        user.DisplayName,
        user.Role.ToString(),
        user.IsVerified);
  }
}
