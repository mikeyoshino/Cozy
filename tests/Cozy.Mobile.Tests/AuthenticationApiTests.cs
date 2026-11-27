namespace Cozy.Mobile.Tests;

using System.Net;
using System.Text;
using System.Text.Json;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Tests.Fakes;
using Xunit;

public sealed class AuthenticationApiTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;
  private const string Session = """
    {"success":true,"data":{"accessToken":"access","refreshToken":"refresh","user":{"id":"6f31552b-7b2d-45f1-8753-acb4acd1b72f","phoneNumber":null,"email":"member@example.com","displayName":"Cozy member","role":"User","isVerified":false}}}
    """;

  [Theory]
  [InlineData(false, "/api/v1/auth/email/login")]
  [InlineData(true, "/api/v1/auth/email/register")]
  public async Task Email_routes_preserve_the_exact_password_and_nullable_phone(bool register, string path)
  {
    using var http = new HttpClient(new Handler(async request =>
    {
      Assert.Equal(HttpMethod.Post, request.Method);
      Assert.Equal(path, request.RequestUri!.AbsolutePath);
      using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(Ct));
      Assert.Equal("  long password😀  ", body.RootElement.GetProperty("password").GetString());
      Assert.Equal("member@example.com", body.RootElement.GetProperty("email").GetString());
      return Json(HttpStatusCode.OK, Session);
    })) { BaseAddress = new Uri("http://localhost") };
    ICozyApi api = new CozyApi(http);
    var result = register
      ? await api.RegisterEmailAsync(new("member@example.com", "  long password😀  "), Ct)
      : await api.LoginEmailAsync(new("member@example.com", "  long password😀  "), Ct);
    Assert.True(result.Success);
    Assert.Null(result.Data!.User.PhoneNumber);
    Assert.Equal("member@example.com", result.Data.User.Email);
    Assert.Equal("User", result.Data.User.Role);
  }

  [Fact]
  public async Task Otp_request_and_verify_use_challenge_protocol_on_the_same_client()
  {
    var id = Guid.NewGuid();
    var paths = new List<string>();
    using var http = new HttpClient(new Handler(async request =>
    {
      paths.Add(request.RequestUri!.AbsolutePath);
      using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(Ct));
      if (paths.Count == 1)
      {
        Assert.Equal("signup", body.RootElement.GetProperty("purpose").GetString());
        return Json(HttpStatusCode.OK, $$$"""
          {"success":true,"data":{"challengeId":"{{{id}}}","serverNow":"2026-11-26T12:00:00Z","expiresAt":"2026-11-26T12:05:00Z","resendAllowedAt":"2026-11-26T12:01:00Z","developmentCode":"123456"}}
          """);
      }
      Assert.Equal(id, body.RootElement.GetProperty("challengeId").GetGuid());
      Assert.Equal("123456", body.RootElement.GetProperty("otpCode").GetString());
      Assert.False(body.RootElement.TryGetProperty("phoneNumber", out _));
      Assert.False(body.RootElement.TryGetProperty("displayName", out _));
      return Json(HttpStatusCode.OK, Session);
    })) { BaseAddress = new Uri("http://localhost") };
    var api = new CozyApi(http);
    var request = await api.RequestOtpAsync(new("+66812345678", "signup"), Ct);
    Assert.True(request.Success);
    Assert.Equal(TimeSpan.FromMinutes(5), request.Data!.ExpiresAt - request.Data.ServerNow);
    Assert.Equal(TimeSpan.FromSeconds(60), request.Data.ResendAllowedAt - request.Data.ServerNow);
    Assert.True((await api.VerifyOtpAsync(new(request.Data.ChallengeId, request.Data.DevelopmentCode!), Ct)).Success);
    Assert.Equal(new[] { "/api/v1/auth/otp/request", "/api/v1/auth/otp/verify" }, paths);
  }

  [Theory]
  [InlineData(401, 1003)]
  [InlineData(429, 105)]
  [InlineData(503, 1009)]
  public async Task Auth_errors_are_not_success_shaped_fallbacks(int status, int code)
  {
    using var http = new HttpClient(new Handler(_ => Task.FromResult(Json((HttpStatusCode)status,
      $$"""{"success":false,"code":{{code}},"message":"Authentication failed","data":null}""")))) { BaseAddress = new Uri("http://localhost") };
    var result = await new CozyApi(http).LoginEmailAsync(new("member@example.com", "password"), Ct);
    Assert.False(result.Success);
    Assert.Null(result.Data);
    Assert.Equal(status, result.HttpStatus);
    Assert.Equal(code, result.Code);
  }

  [Fact]
  public async Task Fake_authentication_fails_by_default_and_is_configurable()
  {
    var api = new FakeCozyApi();
    Assert.False((await api.LoginEmailAsync(new("a@example.com", "password"), Ct)).Success);
    Assert.False((await api.RegisterEmailAsync(new("a@example.com", "password"), Ct)).Success);
    Assert.False((await api.RequestOtpAsync(new("+66812345678", "login"), Ct)).Success);
    Assert.False((await api.VerifyOtpAsync(new(Guid.NewGuid(), "123456"), Ct)).Success);
    api.LoginEmailResult = ApiResult<AuthSessionResponse>.Ok(new("access", "refresh", new(Guid.NewGuid(), null, "Cozy member", "User", false)));
    Assert.True((await api.LoginEmailAsync(new("a@example.com", "password"), Ct)).Success);
  }

  private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
    new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

  private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
  }
}
