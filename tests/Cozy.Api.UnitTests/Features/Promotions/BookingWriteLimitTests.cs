namespace Cozy.Api.UnitTests.Features.Promotions;

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Cozy.Api.Features.Bookings;
using Cozy.Contracts.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

public sealed class BookingWriteLimitTests
{
  [Fact]
  public async Task Booking_write_limit_is_shared_per_account_without_consuming_webhook_capacity()
  {
    var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
    using var host = new WebApplicationFactory<BookingsController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("BookingPayments:Provider", "Stripe");
      builder.UseSetting("BookingPayments:Stripe:SecretKey", "sk_test_fixture");
      builder.UseSetting("BookingPayments:Stripe:WebhookSecret", "whsec_booking_fixture");
      builder.ConfigureTestServices(s => s.PostConfigure<JwtBearerOptions>("Bearer", o =>
      {
        o.TokenValidationParameters.ValidIssuer = "limit-test";
        o.TokenValidationParameters.ValidAudience = "cozy.app";
        o.TokenValidationParameters.IssuerSigningKey = key;
      }));
    });
    var ct = TestContext.Current.CancellationToken;
    using var client = host.CreateClient();
    void SignIn()
    {
      var jwt = new JwtSecurityToken("limit-test", "cozy.app", [new Claim("sub", Guid.NewGuid().ToString())],
        expires: DateTime.UtcNow.AddMinutes(10), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(jwt));
    }
    const string hold = "/api/v1/bookings/holds";
    var booking = $"/api/v1/me/bookings/{Guid.NewGuid():D}";
    async Task<HttpResponseMessage> Post(string route)
    {
      using var body = new StringContent("{", Encoding.UTF8, "application/json");
      return await client.PostAsync(route, body, ct);
    }
    SignIn();
    for (int i = 0; i < 20; i++)
    {
      using var accepted = await Post(hold);
      Assert.Equal(HttpStatusCode.BadRequest, accepted.StatusCode);
    }
    foreach (var route in new[] { hold, booking + "/checkout", booking + "/release", "/api/v1/ticketing/orders" })
    {
      using var rejected = await Post(route);
      Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
      Assert.NotNull(rejected.Headers.RetryAfter);
      var envelope = await rejected.Content.ReadFromJsonAsync<ApiResponse<object>>(ct);
      Assert.Equal((int)CommonErrorCode.TooManyRequests, envelope!.Code);
    }
    using var webhook = await Post("/api/v1/payments/bookings/callback");
    Assert.Equal(HttpStatusCode.Unauthorized, webhook.StatusCode);
    SignIn();
    using var another = await Post(hold);
    Assert.Equal(HttpStatusCode.BadRequest, another.StatusCode);
  }
}
