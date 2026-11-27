namespace Cozy.Contracts.Features.Identity.Authentication;

using Cozy.Contracts.Features.Identity.VerifyOtp;

public record AuthSessionResponse(string AccessToken, string RefreshToken, AuthUser User);
