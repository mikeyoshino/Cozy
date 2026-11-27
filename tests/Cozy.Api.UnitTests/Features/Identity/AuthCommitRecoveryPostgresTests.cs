namespace Cozy.Api.UnitTests.Features.Identity;

using System.Data.Common;
using Cozy.Application.Abstractions;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

public sealed class AuthCommitRecoveryPostgresTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Email_registration_recovers_lost_commit_acknowledgement_without_returning_duplicate()
  {
    var fault = new LostCommitAcknowledgement();
    await using var test = await AuthTestDatabase.CreateAsync(fault);
    await using var db = test.Open();
    fault.Armed = true;
    var result = await test.Email(db).RegisterAsync(new("member@example.com", "long password"), Ct);
    Assert.True(fault.Triggered);
    Assert.True(result.IsSuccess);
    await using var observer = test.Open();
    Assert.Single(await observer.Users.ToListAsync(Ct));
  }

  [Fact]
  public async Task Otp_request_recovers_lost_commit_acknowledgement_and_sends_exactly_once()
  {
    var fault = new LostCommitAcknowledgement();
    await using var test = await AuthTestDatabase.CreateAsync(fault);
    await using var db = test.Open();
    var delivery = new CountingDelivery();
    fault.Armed = true;
    var result = await test.Otp(db, delivery).RequestAsync(new("+66812345678", "signup"), Ct);
    Assert.True(fault.Triggered);
    Assert.True(result.IsSuccess);
    Assert.Equal(1, delivery.Calls);
    await using var observer = test.Open();
    Assert.True((await observer.OtpChallenges.SingleAsync(Ct)).IsDelivered);
  }

  [Fact]
  public async Task Accepted_verification_recovers_lost_commit_acknowledgement_without_returning_used()
  {
    var fault = new LostCommitAcknowledgement();
    await using var test = await AuthTestDatabase.CreateAsync(fault);
    await using var db = test.Open();
    var auth = test.Otp(db);
    var challenge = (await auth.RequestAsync(new("+66812345678", "signup"), Ct)).Value!;
    fault.Armed = true;
    var result = await auth.VerifyAsync(new(challenge.ChallengeId, "123456"), Ct);
    Assert.True(fault.Triggered);
    Assert.True(result.IsSuccess);
    await using var observer = test.Open();
    Assert.NotNull((await observer.OtpChallenges.SingleAsync(Ct)).ConsumedAt);
    Assert.Single(await observer.Users.ToListAsync(Ct));
  }

  [Fact]
  public async Task Failed_verification_recovers_lost_commit_acknowledgement_without_double_counting()
  {
    var fault = new LostCommitAcknowledgement();
    await using var test = await AuthTestDatabase.CreateAsync(fault);
    await using var db = test.Open();
    var auth = test.Otp(db);
    var challenge = (await auth.RequestAsync(new("+66812345678", "signup"), Ct)).Value!;
    fault.Armed = true;
    var result = await auth.VerifyAsync(new(challenge.ChallengeId, "999999"), Ct);
    Assert.True(fault.Triggered);
    Assert.Equal(ApiError.From(IdentityErrorCode.OtpInvalid), result.Error);
    await using var observer = test.Open();
    Assert.Equal(1, (await observer.OtpChallenges.SingleAsync(Ct)).FailedAttempts);
  }

  [Fact]
  public async Task Aborted_transaction_is_retried_instead_of_reusing_uncommitted_session()
  {
    var fault = new BeforeCommitFailure();
    await using var test = await AuthTestDatabase.CreateAsync(fault);
    await using var db = test.Open();
    fault.Armed = true;
    var result = await test.Email(db).RegisterAsync(new("member@example.com", "long password"), Ct);
    Assert.True(fault.Triggered);
    Assert.True(result.IsSuccess);
    await using var observer = test.Open();
    Assert.Equal(result.Value!.User.Id, (await observer.Users.SingleAsync(Ct)).Id.Value);
  }

  private sealed class BeforeCommitFailure : DbTransactionInterceptor
  {
    public bool Armed { get; set; }
    public bool Triggered { get; private set; }
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData,
      InterceptionResult result, CancellationToken ct = default)
    {
      if (Armed && !Triggered)
      {
        Triggered = true;
        throw new TimeoutException("Simulated connection failure before PostgreSQL committed.");
      }
      return ValueTask.FromResult(result);
    }
  }

  private sealed class LostCommitAcknowledgement : DbTransactionInterceptor
  {
    public bool Armed { get; set; }
    public bool Triggered { get; private set; }
    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken ct = default)
    {
      if (Armed && !Triggered)
      {
        Triggered = true;
        throw new TimeoutException("Simulated lost acknowledgement after PostgreSQL committed.");
      }
      return Task.CompletedTask;
    }
  }

  private sealed class CountingDelivery : IOtpDelivery
  {
    public int Calls { get; private set; }
    public bool IsAvailable => true;
    public bool IsDevelopmentMock => true;
    public Task<Result<bool>> SendAsync(string phoneNumber, string code, CancellationToken ct)
    {
      Calls++;
      return Task.FromResult<Result<bool>>(true);
    }
  }
}
