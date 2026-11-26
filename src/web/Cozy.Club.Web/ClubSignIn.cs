namespace Cozy.Club.Web;

using System.Security.Claims;
using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

public static class ClubSignIn
{
  public const string StudioHome = "/studio/floor";
  internal const string VenueClaim = "cozy.club.selected-venue";

  internal static ClubVenueSummary? SelectedVenue(ClaimsPrincipal principal, ClubVenueSummary[] venues)
  {
    var preferred = principal.FindFirstValue(VenueClaim);
    return venues.FirstOrDefault(venue => venue.Id.ToString() == preferred) ?? venues.FirstOrDefault();
  }

  public static void AddClubSignIn(this WebApplicationBuilder builder)
  {
    var config = builder.Configuration.GetSection("ClubAuth");
    var authentication = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
      .AddCookie(options =>
      {
        options.Cookie.Name = "Cozy.Club.Session";
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.SlidingExpiration = false;
        options.LoginPath = "/account";
        options.AccessDeniedPath = "/account";
        options.Events.OnRedirectToLogin = context =>
        {
          context.Response.Redirect(context.Request.Path.StartsWithSegments("/admin") ? "/admin/login" : context.RedirectUri);
          return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
          context.Response.Redirect(context.Request.Path.StartsWithSegments("/admin") ? "/admin/login?error=1" : context.RedirectUri);
          return Task.CompletedTask;
        };
        options.Events.OnValidatePrincipal = context =>
        {
          // The circuit receives the authenticated principal after the HTTP request has ended.
          // Attach its token server-side without sending it to the browser's component state.
          if (context.Principal?.Identity is ClaimsIdentity identity
            && context.Properties.GetTokenValue("access_token") is { } accessToken
            && !identity.HasClaim(claim => claim.Type == ClubApiClient.TokenClaim))
          {
            identity.AddClaim(new Claim(ClubApiClient.TokenClaim, accessToken));
          }
          return Task.CompletedTask;
        };
      });
    builder.Services.AddAuthorization();

    if (string.IsNullOrWhiteSpace(config["Authority"]))
    {
      return;
    }

    authentication.AddOpenIdConnect(options =>
    {
      options.Authority = config["Authority"];
      options.ClientId = config["ClientId"] ?? throw new InvalidOperationException("Configure ClubAuth:ClientId.");
      options.ClientSecret = config["ClientSecret"];
      options.ResponseType = OpenIdConnectResponseType.Code;
      options.UsePkce = true;
      options.SaveTokens = true;
      options.Scope.Add("email");
      options.Scope.Add(config["Scope"] ?? "cozy.club");
      options.Events.OnTicketReceived = VerifyClubAccountAsync;
    });
  }

  private static async Task VerifyClubAccountAsync(TicketReceivedContext context)
  {
    var properties = context.Properties!;
    var token = properties.GetTokenValue("access_token");
    var client = context.HttpContext.RequestServices.GetRequiredService<ClubApiClient>();
    var account = token is null ? null : await client.GetAccountAsync(token, context.HttpContext.RequestAborted);

    if (account is null)
    {
      context.HandleResponse();
      context.Response.Redirect("/account?access=denied");
      return;
    }

    var email = account.Email ?? context.Principal?.FindFirstValue(ClaimTypes.Email) ?? context.Principal?.FindFirstValue("email");
    context.Principal = PrincipalFor(account with { Email = email });
    if (DateTimeOffset.TryParse(properties.GetTokenValue("expires_at"), out var expiry))
    {
      properties.ExpiresUtc = expiry;
    }
  }

  internal static ClaimsPrincipal PrincipalFor(ClubAccount account)
  {
    var identity = new ClaimsIdentity(
    [
      new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
      new Claim(ClaimTypes.Name, account.DisplayName ?? account.Id.ToString()),
      new Claim(ClaimTypes.Role, account.Role)
    ], CookieAuthenticationDefaults.AuthenticationScheme);
    if (!string.IsNullOrWhiteSpace(account.Email))
    {
      identity.AddClaim(new Claim(ClaimTypes.Email, account.Email));
    }

    return new ClaimsPrincipal(identity);
  }
}
