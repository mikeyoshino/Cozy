namespace Cozy.Mobile.Tests.Fakes;

using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Mobile.Core.Api;

public static class FakeCozyApiAuthExtensions
{
  public static AuthUser AnyUser(string? phone = "+66812345678", string? email = null) =>
    new(Guid.Parse("6f31552b-7b2d-45f1-8753-acb4acd1b72f"), phone, "Cozy member", "User", true, email);

  public static AuthSessionResponse Session(string token = "token-1", string? phone = "+66812345678", string? email = null) =>
    new(token, "refresh", AnyUser(phone, email));

  public static VerifyOtpResponse Verified(string token = "token-1", string? phone = "+66812345678", string? email = null) =>
    new(token, "refresh", AnyUser(phone, email));

  public static GetMeResponse Me(string tokenOwner = "Cozy member", string? phone = "+66812345678", string? email = null) =>
    new(Guid.Parse("6f31552b-7b2d-45f1-8753-acb4acd1b72f"), phone, tokenOwner, "User", true, email);

  public static ApiResult<T> Fail<T>(int status, int code, string message = "failed") =>
    ApiResult<T>.Fail(code, message, httpStatus: status);
}
