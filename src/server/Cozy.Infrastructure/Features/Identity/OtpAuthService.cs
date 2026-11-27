namespace Cozy.Infrastructure.Features.Identity;

using System.Globalization;
using System.Security.Cryptography;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Infrastructure.Persistence;
using Npgsql;

public sealed class OtpAuthService(CozyDbContext db, AuthTransactionLocks locks, IOtpCodeVerifier verifier,
  IOtpDelivery delivery, ITokenService tokens, TimeProvider time) : IOtpAuthService
{
  public async Task<Result<RequestOtpResponse>> RequestAsync(RequestOtpCommand command, CancellationToken ct)
  {
    if (!new RequestOtpValidator().Validate(command).IsValid)
      return ApiError.From(CommonErrorCode.ValidationFailed);
    if (!delivery.IsAvailable) return ApiError.From(IdentityErrorCode.DeliveryUnavailable);
    AuthInputRules.TryNormalizePhone(command.PhoneNumber, command.Purpose == "signup", out var phone);
    var code = delivery.IsDevelopmentMock ? "123456" : RandomNumberGenerator.GetInt32(1000000).ToString("D6", CultureInfo.InvariantCulture);
    var requested = await AuthTransactions.ExecuteAsync<Result<OtpChallenge>>(db, locks, "phone:" + phone, async () =>
    {
      var now = time.GetUtcNow();
      var latest = await db.OtpChallenges.Where(challenge => challenge.PhoneNumber == phone)
        .OrderByDescending(challenge => challenge.CreatedAt).FirstOrDefaultAsync(ct);
      if (latest is not null && now < latest.CreatedAt.AddSeconds(60))
        return ApiError.From(IdentityErrorCode.OtpCooldown);
      var old = await db.OtpChallenges.Where(challenge =>
        challenge.PhoneNumber == phone && challenge.InvalidatedAt == null && challenge.ConsumedAt == null).ToListAsync(ct);
      foreach (var challenge in old) challenge.Invalidate(now);
      var created = OtpChallenge.Create(phone, command.Purpose, verifier.Encode(code), now);
      db.Repository<OtpChallenge>().Add(created);
      await db.SaveChangesAsync(ct);
      return created;
    }, ct);
    if (!requested.IsSuccess) return requested.Error!;
    var challenge = requested.Value!;

    // Delivery is outside the retryable transaction: one committed request sends SMS only once.
    var sent = await delivery.SendAsync(phone, code, ct);
    if (!sent.IsSuccess || !sent.Value)
      return sent.Error ?? ApiError.From(IdentityErrorCode.DeliveryUnavailable);
    await AuthTransactions.ExecuteAsync(db, locks, "phone:" + phone, async () =>
    {
      var stored = await db.OtpChallenges.SingleAsync(item => item.Id == challenge.Id, ct);
      stored.MarkDelivered();
      await db.SaveChangesAsync(ct);
      return true;
    }, ct);
    return new RequestOtpResponse(challenge.Id, time.GetUtcNow(), challenge.ExpiresAt, challenge.CreatedAt.AddSeconds(60),
      delivery.IsDevelopmentMock ? code : null);
  }

  public async Task<Result<VerifyOtpResponse>> VerifyAsync(VerifyOtpCommand command, CancellationToken ct)
  {
    if (!new VerifyOtpValidator().Validate(command).IsValid)
      return ApiError.From(CommonErrorCode.ValidationFailed);
    var bound = await db.OtpChallenges.AsNoTracking().SingleOrDefaultAsync(challenge => challenge.Id == command.ChallengeId, ct);
    if (bound is null) return ApiError.From(IdentityErrorCode.ChallengeUsed);
    try
    {
      // Failed checks also commit: rolling back an error result would erase the attempt counter.
      return await AuthTransactions.ExecuteAsync<Result<VerifyOtpResponse>>(db, locks, "phone:" + bound.PhoneNumber, async () =>
      {
        var challenge = await db.OtpChallenges.SingleAsync(item => item.Id == command.ChallengeId, ct);
        var check = challenge.Check(verifier.Matches(challenge.CodeVerifier, command.OtpCode), time.GetUtcNow());
        if (check != OtpCheck.Accepted)
        {
          await db.SaveChangesAsync(ct);
          return ApiError.From(check switch
          {
            OtpCheck.Expired => IdentityErrorCode.ChallengeExpired,
            OtpCheck.Locked => IdentityErrorCode.ChallengeLocked,
            OtpCheck.Incorrect => IdentityErrorCode.OtpInvalid,
            _ => IdentityErrorCode.ChallengeUsed
          });
        }
        var users = db.Repository<User>();
        var user = await users.FindAsync(item => item.PhoneNumber == challenge.PhoneNumber, ct);
        ApiError? error = user?.Role == UserRole.Admin ? ApiError.From(CommonErrorCode.Forbidden) :
          challenge.Purpose == "login" && user is null ? ApiError.From(IdentityErrorCode.InvalidCredentials) :
          challenge.Purpose == "signup" && user is not null ? ApiError.From(IdentityErrorCode.DuplicateIdentity) : null;
        if (error is not null)
        {
          await db.SaveChangesAsync(ct);
          return error;
        }
        if (user is null)
        {
          user = User.Register(challenge.PhoneNumber, "Cozy member");
          users.Add(user);
        }
        user.Verify();
        await db.SaveChangesAsync(ct);
        var session = AuthSessions.Create(user, tokens);
        return new VerifyOtpResponse(session.AccessToken, session.RefreshToken, session.User);
      }, ct);
    }
    catch (DbUpdateException exception) when (exception.InnerException is PostgresException
      { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_users_phone_number" })
    {
      return ApiError.From(IdentityErrorCode.DuplicateIdentity);
    }
  }
}
