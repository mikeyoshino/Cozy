namespace Cozy.Api.UnitTests;

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using Cozy.Club.Api.Features.Identity;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

public sealed class ClubApiAccessTests
{
  [Theory]
  [InlineData(null, "cozy.club", HttpStatusCode.Unauthorized)]
  [InlineData("User", "cozy.club", HttpStatusCode.Forbidden)]
  [InlineData("Store", "cozy.app", HttpStatusCode.Unauthorized)]
  [InlineData("Store", "cozy.club", HttpStatusCode.OK)]
  public async Task Account_requires_a_club_token_for_a_store(string? role, string audience, HttpStatusCode expected)
  {
    var userId = Guid.NewGuid();
    var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
    using var factory = new WebApplicationFactory<ClubAccountController>().WithWebHostBuilder(builder =>
      builder.ConfigureTestServices(services =>
      {
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.PostConfigure<JwtBearerOptions>("Bearer", options =>
        {
          options.TokenValidationParameters.ValidIssuer = "club-test";
          options.TokenValidationParameters.ValidAudience = "cozy.club";
          options.TokenValidationParameters.IssuerSigningKey = key;
        });
      }));
    using var client = factory.CreateClient();
    if (role is not null)
    {
      var jwt = new JwtSecurityToken("club-test", audience,
        [new Claim("sub", userId.ToString()), new Claim("role", role)],
        expires: DateTime.UtcNow.AddMinutes(1), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(jwt));
    }

    var cancellationToken = TestContext.Current.CancellationToken;
    using var response = await client.GetAsync(ClubAccount.Route, cancellationToken);
    Assert.Equal(expected, response.StatusCode);
    var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<ClubAccount>>(cancellationToken);
    Assert.NotNull(envelope);
    Assert.Equal(expected == HttpStatusCode.OK, envelope.Success);
    if (expected == HttpStatusCode.OK)
    {
      Assert.Equal(userId, envelope.Data?.Id);
    }
  }
}
