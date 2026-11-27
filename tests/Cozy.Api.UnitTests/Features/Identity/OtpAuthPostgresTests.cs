namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Application.Abstractions;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class OtpAuthPostgresTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Signup_verifies_phone_and_concurrent_verification_consumes_only_once()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    Guid challenge;
    await using (var requestDb = test.Open())
    {
      var requested = await test.Otp(requestDb).RequestAsync(new("+66 81-234-5678", "signup"), Ct);
      Assert.True(requested.IsSuccess);
      Assert.Equal("123456", requested.Value!.DevelopmentCode);
      challenge = requested.Value.ChallengeId;
      var stored = await requestDb.OtpChallenges.SingleAsync(Ct);
      Assert.DoesNotContain("123456", stored.CodeVerifier);
      Assert.Empty(await requestDb.Users.ToListAsync(Ct));
    }
    await using var first = test.Open();
    await using var second = test.Open();
    var results = await Task.WhenAll(
      test.Otp(first).VerifyAsync(new(challenge, "123456"), Ct),
      test.Otp(second).VerifyAsync(new(challenge, "123456"), Ct));
    Assert.Single(results, r => r.IsSuccess);
    Assert.Equal(ApiError.From(IdentityErrorCode.ChallengeUsed), Assert.Single(results, r => !r.IsSuccess).Error);
    await using var observer = test.Open();
    var user = Assert.Single(await observer.Users.ToListAsync(Ct));
    Assert.Equal("+66812345678", user.PhoneNumber);
    Assert.True(user.IsVerified);
    Assert.NotNull((await observer.OtpChallenges.SingleAsync(Ct)).ConsumedAt);
  }

  [Fact]
  public async Task Wrong_attempts_commit_even_on_failure_and_fifth_attempt_locks()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    Guid challenge;
    await using (var db = test.Open())
      challenge = (await test.Otp(db).RequestAsync(new("+66812345678", "signup"), Ct)).Value!.ChallengeId;
    for (var attempt = 1; attempt <= 5; attempt++)
    {
      await using var db = test.Open();
      var result = await test.Otp(db).VerifyAsync(new(challenge, "999999"), Ct);
      Assert.Equal(ApiError.From(attempt == 5 ? IdentityErrorCode.ChallengeLocked : IdentityErrorCode.OtpInvalid), result.Error);
      await using var observer = test.Open();
      Assert.Equal(attempt, (await observer.OtpChallenges.SingleAsync(Ct)).FailedAttempts);
    }
    await using var final = test.Open();
    Assert.Equal(ApiError.From(IdentityErrorCode.ChallengeLocked),
      (await test.Otp(final).VerifyAsync(new(challenge, "123456"), Ct)).Error);
    Assert.Empty(await final.Users.ToListAsync(Ct));
  }

  [Fact]
  public async Task Unknown_phone_login_never_registers_and_signup_duplicates_never_create_second_user()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var auth = test.Otp(db);
    var login = (await auth.RequestAsync(new("+66812345678", "login"), Ct)).Value!;
    Assert.Equal(ApiError.From(IdentityErrorCode.InvalidCredentials), (await auth.VerifyAsync(new(login.ChallengeId, "123456"), Ct)).Error);
    Assert.Empty(await db.Users.ToListAsync(Ct));
    test.Clock.Now += TimeSpan.FromSeconds(60);
    var signup = (await auth.RequestAsync(new("+66812345678", "signup"), Ct)).Value!;
    Assert.True((await auth.VerifyAsync(new(signup.ChallengeId, "123456"), Ct)).IsSuccess);
    test.Clock.Now += TimeSpan.FromSeconds(60);
    var duplicate = (await auth.RequestAsync(new("+66812345678", "signup"), Ct)).Value!;
    Assert.Equal(ApiError.From(IdentityErrorCode.DuplicateIdentity), (await auth.VerifyAsync(new(duplicate.ChallengeId, "123456"), Ct)).Error);
    Assert.Single(await db.Users.ToListAsync(Ct));
  }

  [Fact]
  public async Task Cooldown_spans_purposes_resend_invalidates_old_id_and_expiry_uses_server_clock()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var auth = test.Otp(db);
    var first = (await auth.RequestAsync(new("+66812345678", "signup"), Ct)).Value!;
    Assert.Equal(test.Clock.Now, first.ServerNow);
    Assert.Equal(test.Clock.Now.AddSeconds(60), first.ResendAllowedAt);
    Assert.Equal(ApiError.From(IdentityErrorCode.OtpCooldown), (await auth.RequestAsync(new("+66812345678", "login"), Ct)).Error);
    test.Clock.Now += TimeSpan.FromSeconds(60);
    var second = (await auth.RequestAsync(new("+66812345678", "signup"), Ct)).Value!;
    Assert.NotEqual(first.ChallengeId, second.ChallengeId);
    Assert.Equal(ApiError.From(IdentityErrorCode.ChallengeUsed), (await auth.VerifyAsync(new(first.ChallengeId, "123456"), Ct)).Error);
    test.Clock.Now = second.ExpiresAt;
    Assert.Equal(ApiError.From(IdentityErrorCode.ChallengeExpired), (await auth.VerifyAsync(new(second.ChallengeId, "123456"), Ct)).Error);
  }

  [Fact]
  public async Task Unavailable_delivery_creates_no_challenge_failed_delivery_is_unusable_and_send_is_after_commit()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var unavailable = test.Otp(db, Cozy.Infrastructure.Features.Identity.OtpDeliverySelection.Create("Production", null));
    Assert.Equal(ApiError.From(IdentityErrorCode.DeliveryUnavailable), (await unavailable.RequestAsync(new("+66812345678", "signup"), Ct)).Error);
    Assert.Empty(await db.OtpChallenges.ToListAsync(Ct));
    var provider = new FailedDelivery(test);
    var failed = await test.Otp(db, provider).RequestAsync(new("+66812345678", "signup"), Ct);
    Assert.Equal(ApiError.From(IdentityErrorCode.DeliveryUnavailable), failed.Error);
    Assert.Equal(1, provider.Calls);
    var stored = await db.OtpChallenges.SingleAsync(Ct);
    Assert.False(stored.IsDelivered);
    Assert.Equal(ApiError.From(IdentityErrorCode.ChallengeUsed), (await test.Otp(db).VerifyAsync(new(stored.Id, "123456"), Ct)).Error);
  }

  [Fact]
  public async Task Legacy_phone_login_preserves_exact_identity_without_fabricated_country_code()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var user = Cozy.Domain.Features.Identity.User.Register("0812345678", "Legacy");
    db.Users.Add(user);
    await db.SaveChangesAsync(Ct);
    var auth = test.Otp(db);
    var requested = (await auth.RequestAsync(new("(081) 234-5678", "login"), Ct)).Value!;
    var result = await auth.VerifyAsync(new(requested.ChallengeId, "123456"), Ct);
    Assert.True(result.IsSuccess);
    Assert.Equal(user.Id.Value, result.Value!.User.Id);
    Assert.Equal("0812345678", result.Value.User.PhoneNumber);
  }

  [Fact]
  public async Task Concurrent_requests_share_phone_cooldown_even_with_different_purposes()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var first = test.Open();
    await using var second = test.Open();
    var results = await Task.WhenAll(
      test.Otp(first).RequestAsync(new("+66 81-234-5678", "signup"), Ct),
      test.Otp(second).RequestAsync(new("+66812345678", "login"), Ct));
    Assert.Single(results, result => result.IsSuccess);
    Assert.Equal(ApiError.From(IdentityErrorCode.OtpCooldown), Assert.Single(results, result => !result.IsSuccess).Error);
    await using var observer = test.Open();
    Assert.Single(await observer.OtpChallenges.ToListAsync(Ct));
  }

  [Fact]
  public async Task Concurrent_signup_challenges_cannot_create_duplicate_phone_accounts()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var firstChallenge = Cozy.Domain.Features.Identity.OtpChallenge.Create("+66812345678", "signup", test.Hasher.Hash("123456"), test.Clock.Now);
    var secondChallenge = Cozy.Domain.Features.Identity.OtpChallenge.Create("+66812345678", "signup", test.Hasher.Hash("123456"), test.Clock.Now);
    firstChallenge.MarkDelivered();
    secondChallenge.MarkDelivered();
    await using (var db = test.Open())
    {
      db.OtpChallenges.AddRange(firstChallenge, secondChallenge);
      await db.SaveChangesAsync(Ct);
    }
    await using var first = test.Open();
    await using var second = test.Open();
    var results = await Task.WhenAll(
      test.Otp(first).VerifyAsync(new(firstChallenge.Id, "123456"), Ct),
      test.Otp(second).VerifyAsync(new(secondChallenge.Id, "123456"), Ct));
    Assert.Single(results, result => result.IsSuccess);
    Assert.Equal(ApiError.From(IdentityErrorCode.DuplicateIdentity), Assert.Single(results, result => !result.IsSuccess).Error);
    await using var observer = test.Open();
    Assert.Single(await observer.Users.ToListAsync(Ct));
  }

  [Fact]
  public async Task Non_mock_delivery_never_returns_a_code_hint_and_can_verify_its_delivered_code()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    var delivery = new SuccessfulDelivery();
    var auth = test.Otp(db, delivery);
    var requested = await auth.RequestAsync(new("+66812345678", "signup"), Ct);
    Assert.True(requested.IsSuccess);
    Assert.Null(requested.Value!.DevelopmentCode);
    Assert.Equal(1, delivery.Calls);
    Assert.Matches(@"\A[0-9]{6}\z", delivery.Code);
    Assert.True((await auth.VerifyAsync(new(requested.Value.ChallengeId, delivery.Code), Ct)).IsSuccess);
  }

  [Fact]
  public async Task Customer_signup_otp_cannot_authenticate_an_existing_platform_admin()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    await using var db = test.Open();
    db.Users.Add(Cozy.Domain.Features.Identity.User.Register("+66812345678", "Administrator", Cozy.Domain.Features.Identity.UserRole.Admin));
    await db.SaveChangesAsync(Ct);
    var auth = test.Otp(db);
    var requested = (await auth.RequestAsync(new("+66812345678", "signup"), Ct)).Value!;
    Assert.Equal(ApiError.From(CommonErrorCode.Forbidden), (await auth.VerifyAsync(new(requested.ChallengeId, "123456"), Ct)).Error);
    Assert.Single(await db.Users.ToListAsync(Ct));
  }

  private sealed class SuccessfulDelivery : IOtpDelivery
  {
    public int Calls { get; private set; }
    public string Code { get; private set; } = "";
    public bool IsAvailable => true;
    public bool IsDevelopmentMock => false;
    public Task<Result<bool>> SendAsync(string phoneNumber, string code, CancellationToken ct)
    {
      Calls++;
      Code = code;
      return Task.FromResult<Result<bool>>(true);
    }
  }

  private sealed class FailedDelivery(AuthTestDatabase test) : IOtpDelivery
  {
    public int Calls { get; private set; }
    public bool IsAvailable => true;
    public bool IsDevelopmentMock => false;
    public async Task<Result<bool>> SendAsync(string phoneNumber, string code, CancellationToken ct)
    {
      Calls++;
      await using var observer = test.Open();
      var challenge = await observer.OtpChallenges.SingleAsync(ct);
      Assert.Equal(phoneNumber, challenge.PhoneNumber);
      Assert.False(challenge.IsDelivered);
      return ApiError.From(IdentityErrorCode.DeliveryUnavailable);
    }
  }
}
