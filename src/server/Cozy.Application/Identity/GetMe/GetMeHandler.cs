namespace Cozy.Application.Identity.GetMe;

using Cozy.Contracts.Identity.GetMe;

public sealed class GetMeHandler(IAppDbContext db, ICurrentUser currentUser)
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

    var user = await db.Users
      .AsNoTracking()
      .FirstOrDefaultAsync(user => user.Id == new UserId(currentUser.UserId), cancellationToken);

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
