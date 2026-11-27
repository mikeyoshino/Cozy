namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Application;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class AuthInputRulesTests
{
  [Fact]
  public void Authentication_validators_are_registered_for_the_mediatr_pipeline()
  {
    using var services = new ServiceCollection().AddApplication().BuildServiceProvider();
    Assert.Single(services.GetServices<IValidator<LoginEmailCommand>>());
    Assert.Single(services.GetServices<IValidator<RegisterEmailCommand>>());
    Assert.Single(services.GetServices<IValidator<RequestOtpCommand>>());
    Assert.Single(services.GetServices<IValidator<VerifyOtpCommand>>());
  }

  [Theory]
  [InlineData("123@example.com", AuthIdentifierKind.Email)]
  [InlineData("member@example.com", AuthIdentifierKind.Email)]
  [InlineData("+66 81-234-5678", AuthIdentifierKind.Phone)]
  [InlineData("0812345678", AuthIdentifierKind.Phone)]
  [InlineData("Member <member@example.com>", AuthIdentifierKind.Invalid)]
  [InlineData("+66abc812345678", AuthIdentifierKind.Invalid)]
  public void Identifier_classification_is_email_first(string value, AuthIdentifierKind expected) =>
    Assert.Equal(expected, AuthInputRules.ClassifyIdentifier(value));

  [Theory]
  [InlineData("+66 81-234-5678", false, "+66812345678")]
  [InlineData(" (081) 234-5678 ", false, "0812345678")]
  [InlineData("0812345678", true, null)]
  [InlineData("+0812345678", true, null)]
  [InlineData("+66abc812345678", false, null)]
  [InlineData("++66812345678", false, null)]
  [InlineData("+６６８１２３４５６７８", false, null)]
  public void Phone_normalization_never_invents_or_merges_identities(string input, bool signup, string? expected)
  {
    Assert.Equal(expected is not null, AuthInputRules.TryNormalizePhone(input, signup, out var actual));
    if (expected is not null) Assert.Equal(expected, actual);
  }

  [Fact]
  public void New_password_length_counts_unicode_code_points_without_composition_rules()
  {
    Assert.True(AuthInputRules.IsNewPassword(new string('a', 12)));
    Assert.True(AuthInputRules.IsNewPassword(string.Concat(Enumerable.Repeat("😀", 12))));
    Assert.False(AuthInputRules.IsNewPassword(string.Concat(Enumerable.Repeat("😀", 6))));
    Assert.True(AuthInputRules.IsNewPassword("  abcdefghij"));
    Assert.False(AuthInputRules.IsNewPassword(new string(' ', 12)));
    Assert.True(AuthInputRules.IsNewPassword(new string('a', 128)));
    Assert.False(AuthInputRules.IsNewPassword(new string('a', 129)));
  }

  [Fact]
  public void Login_does_not_reject_older_short_passwords()
  {
    Assert.True(new LoginEmailValidator().Validate(new LoginEmailCommand("a@example.com", "a")).IsValid);
    Assert.False(new RegisterEmailValidator().Validate(new RegisterEmailCommand("a@example.com", "a")).IsValid);
    Assert.False(new LoginEmailValidator().Validate(new LoginEmailCommand("A <a@example.com>", "password")).IsValid);
  }

  [Fact]
  public void Email_validation_matches_the_persistence_limit_after_trimming_and_normalizing()
  {
    var boundary = new string('a', 308) + "@example.com";
    var oversized = new string('a', 309) + "@example.com";
    Assert.True(AuthInputRules.IsEmail("  " + boundary + "  "));
    Assert.False(AuthInputRules.IsEmail(oversized));
    Assert.False(new RegisterEmailValidator().Validate(new RegisterEmailCommand(oversized, "long password")).IsValid);
    Assert.False(new LoginEmailValidator().Validate(new LoginEmailCommand(oversized, "password")).IsValid);
  }

  [Theory]
  [InlineData("login", "0812345678", true)]
  [InlineData("signup", "0812345678", false)]
  [InlineData("signup", "+66812345678", true)]
  [InlineData("signup", "+0812345678", false)]
  [InlineData("Login", "+66812345678", false)]
  public void Requests_are_purpose_bound(string purpose, string phone, bool valid) =>
    Assert.Equal(valid, new RequestOtpValidator().Validate(new RequestOtpCommand(phone, purpose)).IsValid);

  [Theory]
  [InlineData("123456", true)]
  [InlineData("１２３４５６", false)]
  [InlineData("abcdef", false)]
  [InlineData("12345", false)]
  [InlineData("123456\n", false)]
  [InlineData("123456\r\n", false)]
  public void Verification_requires_six_ascii_digits(string code, bool valid) =>
    Assert.Equal(valid, new VerifyOtpValidator().Validate(new VerifyOtpCommand(Guid.NewGuid(), code)).IsValid);
}
