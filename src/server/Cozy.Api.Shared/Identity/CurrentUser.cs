namespace Cozy.Api.Shared.Identity;

using System.Security.Claims;

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
  public Guid UserId
  {
    get
    {
      var value = httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
      return Guid.TryParse(value, out var userId) ? userId : Guid.Empty;
    }
  }

  public string Role => httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

  public bool IsAuthenticated => UserId != Guid.Empty;
}
