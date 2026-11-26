namespace Cozy.Club.Web;
using System.Net.Http.Headers;
using System.Security.Claims;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Localization;

public sealed class PlatformAdminSessions(IMemoryCache cache)
{
  public const string Policy = "PlatformAdmin";
  public const string SessionClaim = "cozy.platform-admin.session";
  public string Create(string token)
  {
    var id = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    cache.Set("admin:" + id, token, TimeSpan.FromMinutes(25));
    return id;
  }

  public string? Token(ClaimsPrincipal user)
  {
    return user.IsInRole("Admin") && user.FindFirstValue(SessionClaim)is { } id ? cache.Get<string>("admin:" + id) : null;
  }

  public void Remove(ClaimsPrincipal user)
  {
    if (user.FindFirstValue(SessionClaim)is { } id)
    {
      cache.Remove("admin:" + id);
    }
  }
}

public static class PlatformAdminEndpoints
{
  public static void AddPlatformAdmin(this WebApplicationBuilder builder)
  {
    builder.Services.AddMemoryCache();
    builder.Services.AddSingleton<PlatformAdminSessions>();
    builder.Services.AddAuthorization(options => options.AddPolicy(PlatformAdminSessions.Policy, policy => policy.RequireRole("Admin").RequireClaim(PlatformAdminSessions.SessionClaim)));
    builder.Services.AddHttpClient("PlatformApi", http => http.BaseAddress = new Uri(builder.Configuration["PlatformApi:BaseUrl"] ?? "https://localhost:7100"));
    builder.Services.AddScoped<PlatformAdminClient>();
  }

  public static void MapPlatformAdmin(this WebApplication app)
  {
    app.MapGet("/admin/media/{id:guid}/{variant}", async (Guid id, string variant, HttpContext context, IHttpClientFactory factory, PlatformAdminSessions sessions) =>
    {
      if (variant is not ("thumbnail" or "medium" or "large"))
      {
        return Results.NotFound();
      }

      var token = sessions.Token(context.User);
      if (token is null)
      {
        return Results.Unauthorized();
      }

      using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v2/media/{id}/{variant}");
      request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
      using var response = await factory.CreateClient("PlatformApi").SendAsync(request, context.RequestAborted);
      if (!response.IsSuccessStatusCode)
      {
        return Results.StatusCode((int)response.StatusCode);
      }

      context.Response.Headers.CacheControl = "private, no-store";
      return Results.File(await response.Content.ReadAsByteArrayAsync(context.RequestAborted), "image/webp");
    }).RequireAuthorization(PlatformAdminSessions.Policy);
    app.MapPost("/admin/sign-in", async (HttpContext context, IAntiforgery antiforgery, IHttpClientFactory factory, PlatformAdminSessions sessions) =>
    {
      await antiforgery.ValidateRequestAsync(context);
      var form = await context.Request.ReadFormAsync(context.RequestAborted);
      if (form["password"].ToString().Length > 1024)
      {
        return Results.LocalRedirect("/admin/login?error=1");
      }

      try
      {
        using var response = await factory.CreateClient("PlatformApi").PostAsJsonAsync("api/v1/admin/auth/login", new { phoneNumber = form["phoneNumber"].ToString(), password = form["password"].ToString() }, context.RequestAborted);
        if (!response.IsSuccessStatusCode)
        {
          return Results.LocalRedirect("/admin/login?error=1");
        }

        var result = await response.Content.ReadFromJsonAsync<ApiResponse<VerifyOtpResponse>>(context.RequestAborted);
        if (result?.Data is not { User.Role: "Admin" } data)
        {
          return Results.LocalRedirect("/admin/login?error=1");
        }

        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, data.User.Id.ToString()), new Claim(ClaimTypes.Name, data.User.DisplayName), new Claim(ClaimTypes.Role, "Admin"), new Claim(PlatformAdminSessions.SessionClaim, sessions.Create(data.AccessToken)) }, CookieAuthenticationDefaults.AuthenticationScheme);
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = false, ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(25) });
        return Results.LocalRedirect("/admin/feed");
      }
      catch (HttpRequestException)
      {
        return Results.LocalRedirect("/admin/login?error=1");
      }
      catch (TaskCanceledException)
      {
        return Results.LocalRedirect("/admin/login?error=1");
      }
    });
    app.MapPost("/admin/sign-out", async (HttpContext context, IAntiforgery antiforgery, PlatformAdminSessions sessions) =>
    {
      await antiforgery.ValidateRequestAsync(context);
      sessions.Remove(context.User);
      await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
      return Results.LocalRedirect("/admin/login");
    });
  }
}

public sealed class PlatformAdminClient(IHttpClientFactory factory, AuthenticationStateProvider authentication, PlatformAdminSessions sessions, IStringLocalizer<AdminResource> L)
{
  public async Task<T> SendAsync<T>(string path, object? body = null)
  {
    var principal = (await authentication.GetAuthenticationStateAsync()).User;
    var token = sessions.Token(principal) ?? throw new InvalidOperationException(L["Text087"]);
    using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path);
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    if (body is not null)
    {
      request.Content = JsonContent.Create(body);
    }

    using var response = await factory.CreateClient("PlatformApi").SendAsync(request);
    if (!response.IsSuccessStatusCode)
    {
      throw new InvalidOperationException(response.StatusCode == System.Net.HttpStatusCode.Conflict ? L["Text088"] : L["Text089"]);
    }

    var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<T>>();
    return envelope is { Success: true, Data: not null } ? envelope.Data : throw new InvalidOperationException(L["Text090"]);
  }
}
