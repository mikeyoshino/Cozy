namespace Cozy.Features.Identity.GetMe;

public static class GetMe
{
  public static class Route
  {
    public const string Pattern = "api/v1/me";
    public const string Name = "me.get";
  }

  public sealed record Query : IRequest<Result<Response>>;

  public sealed record Response(Guid Id, string PhoneNumber, string DisplayName, string Role, bool IsVerified);
}
