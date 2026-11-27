namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Domain.Features.Identity;
using Xunit;

public sealed class OtpChallengeTests
{
  private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

  [Fact]
  public void Challenge_is_unusable_until_delivered_and_consumed_only_once()
  {
    var challenge = OtpChallenge.Create("+66812345678", "signup", "salted-verifier", Now);
    Assert.Equal(Now.AddMinutes(5), challenge.ExpiresAt);
    Assert.Equal(0, challenge.FailedAttempts);
    Assert.Equal(OtpCheck.Unavailable, challenge.Check(true, Now));
    challenge.MarkDelivered();
    Assert.Equal(OtpCheck.Accepted, challenge.Check(true, Now));
    Assert.Equal(Now, challenge.ConsumedAt);
    Assert.Equal(OtpCheck.Unavailable, challenge.Check(true, Now));
  }

  [Fact]
  public void Fifth_wrong_code_locks_even_if_later_code_is_correct()
  {
    var challenge = OtpChallenge.Create("+66812345678", "login", "hash", Now);
    challenge.MarkDelivered();
    for (var attempt = 1; attempt < 5; attempt++)
      Assert.Equal(OtpCheck.Incorrect, challenge.Check(false, Now));
    Assert.Equal(OtpCheck.Locked, challenge.Check(false, Now));
    Assert.Equal(5, challenge.FailedAttempts);
    Assert.Equal(OtpCheck.Locked, challenge.Check(true, Now));
  }

  [Fact]
  public void Exact_expiry_and_invalidation_reject_correct_code()
  {
    var challenge = OtpChallenge.Create("+66812345678", "login", "hash", Now);
    challenge.MarkDelivered();
    Assert.Equal(OtpCheck.Expired, challenge.Check(true, challenge.ExpiresAt));
    challenge.Invalidate(Now);
    Assert.Equal(OtpCheck.Unavailable, challenge.Check(true, Now));
  }
}
