namespace Cozy.Club.Web;

using System.Net;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

public sealed class ClubOnboardingClient(HttpClient http, ClubApiClient accounts)
{
  public async Task<HttpStatusCode> RegisterAsync(OnboardingRegistration registration, CancellationToken ct)
  {
    using var response = await http.PostAsJsonAsync(OnboardingRegistration.Route, registration, ct);
    return response.StatusCode;
  }

  public async Task<HttpStatusCode> SignInAsync(HttpContext context, OnboardingLogin credentials, CancellationToken ct)
  {
    using var response = await http.PostAsJsonAsync(OnboardingLogin.Route, credentials, ct);
    if (!response.IsSuccessStatusCode)
    {
      return response.StatusCode;
    }

    var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<OnboardingSession>>(ct);
    if (envelope is not { Success: true, Data: { } session })
    {
      return HttpStatusCode.BadGateway;
    }

    var account = await accounts.GetAccountAsync(session.AccessToken, ct);
    if (account == null)
    {
      return HttpStatusCode.Unauthorized;
    }

    var properties = new AuthenticationProperties { ExpiresUtc = session.ExpiresAt, AllowRefresh = false };
    properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = session.AccessToken }]);
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ClubSignIn.PrincipalFor(account), properties);
    return HttpStatusCode.OK;
  }
}
