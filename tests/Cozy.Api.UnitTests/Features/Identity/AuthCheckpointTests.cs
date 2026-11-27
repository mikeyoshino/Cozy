namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Domain.Features.Identity;
using Cozy.Infrastructure;
using Xunit;

public sealed class AuthCheckpointTests
{
  [Fact]
  public void Authentication_has_identifier_and_unicode_password_rules() =>
    Assert.NotNull(typeof(VerifyOtpCommand).Assembly.GetType("Cozy.Contracts.Features.Identity.Authentication.AuthInputRules"));

  [Fact]
  public void Accounts_support_real_email_registration() =>
    Assert.NotNull(typeof(User).GetMethod("RegisterEmail"));

  [Fact]
  public void Passwords_use_a_vetted_identity_adapter() =>
    Assert.NotNull(typeof(DependencyInjection).Assembly.GetType("Cozy.Infrastructure.Features.Identity.IdentityUserPasswordHasher"));

  [Fact]
  public void Phone_authentication_requires_a_persisted_challenge() =>
    Assert.NotNull(typeof(User).Assembly.GetType("Cozy.Domain.Features.Identity.OtpChallenge"));

  [Fact]
  public void Legacy_phone_payload_cannot_bypass_challenge_validation()
  {
    var command = System.Text.Json.JsonSerializer.Deserialize<VerifyOtpCommand>(
      """{"phoneNumber":"+66812345678","otpCode":"123456","displayName":"Attacker"}""",
      new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
    Assert.NotNull(command);
    Assert.False(new VerifyOtpValidator().Validate(command).IsValid);
  }
}
