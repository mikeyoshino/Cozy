namespace Cozy.Club.Api.Features.Identity;

using System.Security.Claims;
using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.Extensions.Options;

public sealed class ClubLocalTokens(IOptionsMonitor<BearerTokenOptions> options, TimeProvider clock)
{
  public const string Scheme = "ClubLocal";

  public OnboardingSession Issue(Guid ownerId, string email)
  {
    var settings = options.Get(Scheme);
    var now = clock.GetUtcNow();
    var expiry = now.Add(settings.BearerTokenExpiration);
    var identity = new ClaimsIdentity([
      new Claim(ClaimTypes.NameIdentifier, ownerId.ToString()),
      new Claim(ClaimTypes.Name, email),
      new Claim(ClaimTypes.Email, email),
      new Claim(ClaimTypes.Role, "Store")
    ], Scheme);
    var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity),
      new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = expiry }, Scheme);
    return new OnboardingSession(settings.BearerTokenProtector.Protect(ticket), expiry);
  }
}
