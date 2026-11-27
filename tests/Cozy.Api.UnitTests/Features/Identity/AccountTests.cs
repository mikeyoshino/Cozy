namespace Cozy.Api.UnitTests.Features.Identity;

using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;
using Cozy.Api.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Domain.Features.Identity;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class AccountTests
{
  [Fact]
  public void Email_registration_has_no_fabricated_phone_or_private_email_display_name()
  {
    var user = User.RegisterEmail(" Private@Example.com ", "encoded-hash", "Cozy member");
    Assert.Null(user.PhoneNumber);
    Assert.Equal("Private@Example.com", user.Email);
    Assert.Equal("PRIVATE@EXAMPLE.COM", user.NormalizedEmail);
    Assert.Equal("encoded-hash", user.PasswordHash);
    Assert.Equal("Cozy member", user.DisplayName);
    Assert.Equal(UserRole.User, user.Role);
    Assert.False(user.IsVerified);
    user.ReplacePasswordHash("rehash");
    Assert.Equal("rehash", user.PasswordHash);
  }

  [Fact]
  public void Existing_phone_identity_and_verification_are_preserved()
  {
    var user = User.Register("0812345678", "Member", UserRole.Store);
    var id = user.Id;
    var created = user.CreatedAt;
    user.Verify();
    Assert.Equal("0812345678", user.PhoneNumber);
    Assert.Null(user.Email);
    Assert.Null(user.PasswordHash);
    Assert.Equal(id, user.Id);
    Assert.Equal(created, user.CreatedAt);
    Assert.Equal(UserRole.Store, user.Role);
    Assert.True(user.IsVerified);
  }

  [Fact]
  public void Tokens_include_only_present_contacts_and_preserve_subject_role_and_expiry()
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Jwt:Key"] = new string('x', 64), ["Jwt:Issuer"] = "cozy-test", ["Jwt:Audience"] = "cozy"
    }).Build();
    var tokens = new TokenService(configuration);
    var user = User.RegisterEmail("member@example.com", "hash", "Cozy member");
    var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokens.CreateAccessToken(user));
    Assert.DoesNotContain(jwt.Claims, c => c.Type == "phone");
    Assert.Contains(jwt.Claims, c => c.Type == "email" && c.Value == user.Email);
    Assert.Contains(jwt.Claims, c => c.Value == user.Id.Value.ToString());
    Assert.Contains(jwt.Claims, c => c.Value == "User");
    Assert.Equal("cozy-test", jwt.Issuer);
    Assert.InRange(jwt.ValidTo, DateTime.UtcNow.AddMinutes(29), DateTime.UtcNow.AddMinutes(31));
    var phoneJwt = new JwtSecurityTokenHandler().ReadJwtToken(tokens.CreateAccessToken(User.Register("0812345678", "Member")));
    Assert.Contains(phoneJwt.Claims, c => c.Type == "phone" && c.Value == "0812345678");
    Assert.DoesNotContain(phoneJwt.Claims, c => c.Type == "email");
  }

  [Fact]
  public void Legacy_response_keeps_same_json_shape_with_nullable_contacts()
  {
    var user = new AuthUser(Guid.NewGuid(), null, "Cozy member", "User", false, "member@example.com");
    var legacy = new VerifyOtpResponse("access", "refresh", user);
    Assert.IsAssignableFrom<AuthSessionResponse>(legacy);
    using var json = JsonDocument.Parse(JsonSerializer.Serialize(legacy, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    Assert.Equal(3, json.RootElement.EnumerateObject().Count());
    Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("user").GetProperty("phoneNumber").ValueKind);
    Assert.Equal("member@example.com", json.RootElement.GetProperty("user").GetProperty("email").GetString());
  }
}
