namespace Cozy.Api.Features.Identity;

using Cozy.Api.Identity;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

/// <summary>Platform credentials are provisioned out of band; venue credentials never grant this role.</summary>
[ApiController]
public sealed class PlatformAdminAuthController(PlatformAdminLogin login) : ControllerBase
{
  [HttpPost("api/v1/admin/auth/login")]
  [EndpointName("PlatformAdminLogin")]
  [AllowAnonymous]
  [EnableRateLimiting("platform-admin-login")]
  public async Task<IActionResult> Login(AdminLogin input, CancellationToken ct)
  {
    var response = await login.AuthenticateAsync(input.PhoneNumber, input.Password, ct);
    return response is null
      ? Unauthorized(ApiResponse<object>.Fail(ApiError.From(CommonErrorCode.Unauthorized)))
      : Ok(ApiResponse<VerifyOtpResponse>.Ok(response));
  }

  public sealed record AdminLogin(string PhoneNumber, string Password);
}
