namespace Cozy.Api.UnitTests.Features.Identity;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Cozy.Api.Features.Identity;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

public sealed class AuthenticationHttpTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Email_registration_login_and_me_keep_nullable_contacts_and_customer_role()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    using var host = CreateHost(test);
    using var client = host.CreateClient();
    using var register = await client.PostAsJsonAsync(RegisterEmailCommand.RouteTemplate, new RegisterEmailCommand(" Member@Example.com ", "long password😀"), Ct);
    Assert.Equal(HttpStatusCode.OK, register.StatusCode);
    var session = (await register.Content.ReadFromJsonAsync<ApiResponse<AuthSessionResponse>>(Ct))!.Data!;
    Assert.Null(session.User.PhoneNumber);
    Assert.Equal("Member@Example.com", session.User.Email);
    Assert.Equal("Cozy member", session.User.DisplayName);
    Assert.Equal("User", session.User.Role);
    Assert.False(session.User.IsVerified);
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    using var me = await client.GetAsync(GetMeQuery.RouteTemplate, Ct);
    Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    var profile = (await me.Content.ReadFromJsonAsync<ApiResponse<GetMeResponse>>(Ct))!.Data!;
    Assert.Equal(session.User.Id, profile.Id);
    Assert.Null(profile.PhoneNumber);
    Assert.Equal(session.User.Email, profile.Email);
    using var wrong = await client.PostAsJsonAsync(LoginEmailCommand.RouteTemplate, new LoginEmailCommand("member@example.com", "wrong"), Ct);
    using var unknown = await client.PostAsJsonAsync(LoginEmailCommand.RouteTemplate, new LoginEmailCommand("missing@example.com", "wrong"), Ct);
    Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    Assert.Equal(wrong.StatusCode, unknown.StatusCode);
    Assert.Equal(await wrong.Content.ReadAsStringAsync(Ct), await unknown.Content.ReadAsStringAsync(Ct));
    using var login = await client.PostAsJsonAsync(LoginEmailCommand.RouteTemplate, new LoginEmailCommand("MEMBER@example.com", "long password😀"), Ct);
    Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    Assert.Equal(session.User.Id, (await login.Content.ReadFromJsonAsync<ApiResponse<AuthSessionResponse>>(Ct))!.Data!.User.Id);
  }

  [Fact]
  public async Task Production_otp_is_unavailable_and_legacy_verify_payload_is_rejected()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    using var host = CreateHost(test);
    using var client = host.CreateClient();
    using var unavailable = await client.PostAsJsonAsync(RequestOtpCommand.RouteTemplate, new RequestOtpCommand("+66812345678", "signup"), Ct);
    Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
    var envelope = await unavailable.Content.ReadFromJsonAsync<ApiResponse<RequestOtpResponse>>(Ct);
    Assert.False(envelope!.Success);
    Assert.Equal((int)IdentityErrorCode.DeliveryUnavailable, envelope.Code);
    Assert.Null(envelope.Data);
    using var legacy = await client.PostAsJsonAsync(VerifyOtpCommand.RouteTemplate, new { phoneNumber = "+66812345678", otpCode = "123456", displayName = "Admin" }, Ct);
    Assert.Equal(HttpStatusCode.BadRequest, legacy.StatusCode);
  }

  [Fact]
  public async Task Customer_auth_rate_limit_has_a_typed_429_envelope_shared_across_routes()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    using var host = CreateHost(test);
    using var client = host.CreateClient();
    for (var request = 0; request < 10; request++)
    {
      using var accepted = await client.PostAsJsonAsync(LoginEmailCommand.RouteTemplate, new LoginEmailCommand("invalid", ""), Ct);
      Assert.Equal(HttpStatusCode.BadRequest, accepted.StatusCode);
    }
    foreach (var route in new[] { RegisterEmailCommand.RouteTemplate, RequestOtpCommand.RouteTemplate, VerifyOtpCommand.RouteTemplate })
    {
      using var rejected = await client.PostAsJsonAsync(route, new { }, Ct);
      Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
      Assert.NotNull(rejected.Headers.RetryAfter);
      using var json = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync(Ct));
      Assert.False(json.RootElement.GetProperty("success").GetBoolean());
      Assert.Equal((int)CommonErrorCode.TooManyRequests, json.RootElement.GetProperty("code").GetInt32());
    }
  }

  private static WebApplicationFactory<IdentityController> CreateHost(AuthTestDatabase test) =>
    new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", test.ConnectionString);
      builder.UseSetting("Authentication:Otp:Provider", "Unavailable");
      builder.UseSetting("Jwt:Key", "cozy-auth-http-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-auth-test");
      builder.UseSetting("Jwt:Audience", "cozy");
    });
}
